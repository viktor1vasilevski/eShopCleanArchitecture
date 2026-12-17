using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Product;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Infrastructure.Options;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace eShopMonolith.IntegrationTests;

/// <summary>
/// Product images end to end: the product form → Blob Storage (Azurite) → served by the app. The form is posted
/// without JavaScript (the file goes with Save); the script's own call, <c>StageImage</c>, is tested on its own.
/// </summary>
[Collection(WebAppCollection.Name)]
public sealed class ProductImageTests(EShopWebApplicationFactory factory)
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] JpegSignature = [0xFF, 0xD8, 0xFF, 0xE0];

    /// <summary>A file that starts like a real image. The app only checks the header, it does not decode the picture.</summary>
    private static byte[] FakeImage(byte[] signature, int size = 256)
    {
        var bytes = new byte[size];
        Random.Shared.NextBytes(bytes);
        signature.CopyTo(bytes, 0);
        return bytes;
    }

    private static UploadedFile ImageFile(byte[] content, string fileName = "photo.png", string contentType = "image/png") =>
        new("Image", fileName, content, contentType);

    private sealed record Setup(HttpClient Admin, Guid ProductId, Guid CategoryId);

    private async Task<Setup> CreateProductAsAdminAsync(bool active = true)
    {
        var categoryId = await factory.CreateCategoryAsync();
        var productId = await factory.CreateProductAsync(categoryId, CatalogTestData.Unique("Lamp"), active: active);
        return new Setup(await factory.CreateAdminClientAsync(), productId, categoryId);
    }

    /// <summary>The edit form as it is on the page (with its concurrency token), plus <paramref name="changes"/>.</summary>
    private static async Task<HttpResponseMessage> SaveEditFormAsync(
        Setup setup, UploadedFile? file = null, IReadOnlyDictionary<string, string>? changes = null)
    {
        var path = $"/Admin/Products/Edit/{setup.ProductId}";
        var page = await setup.Admin.GetStringAsync(path);
        var fields = new Dictionary<string, string>
        {
            ["Name"] = HttpClientExtensions.InputValue(page, "Name"),
            ["CategoryId"] = setup.CategoryId.ToString(),
            ["Price"] = HttpClientExtensions.InputValue(page, "Price"),
            ["Stock"] = HttpClientExtensions.InputValue(page, "Stock"),
            ["ConcurrencyToken"] = HttpClientExtensions.InputValue(page, "ConcurrencyToken"),
        };
        foreach (var (name, value) in changes ?? new Dictionary<string, string>())
            fields[name] = value;

        return await setup.Admin.SubmitMultipartFormAsync(path, path, fields, file);
    }

    private static Dictionary<string, string> NewProductFields(Guid categoryId, string name, string price = "19.99") => new()
    {
        ["Name"] = name,
        ["CategoryId"] = categoryId.ToString(),
        ["Price"] = price,
        ["Stock"] = "4",
    };

    private async Task<ProductResponse> GetProductAsync(Guid id) =>
        (await factory.WithServiceAsync<IProductService, Result<ProductResponse>>(s => s.GetByIdAsync(id))).Value;

    private async Task<ProductListItemResponse?> FindProductAsync(string name) =>
        (await factory.WithServiceAsync<IProductService, PagedResult<ProductListItemResponse>>(
            s => s.GetPagedAsync(new ProductListRequest { Search = name }))).Items.SingleOrDefault();

    private async Task<List<string>> BlobNamesAsync(string prefix)
    {
        var options = factory.Services.GetRequiredService<IOptions<BlobStorageOptions>>().Value;
        var container = factory.Services.GetRequiredService<BlobServiceClient>().GetBlobContainerClient(options.ContainerName);
        var names = new List<string>();
        if (!await container.ExistsAsync())
            return names;

        await foreach (var blob in container.GetBlobsAsync(BlobTraits.None, BlobStates.None, prefix, default))
            names.Add(blob.Name);
        return names;
    }

    private Task<List<string>> ProductBlobNamesAsync(Guid productId) => BlobNamesAsync($"products/{productId}/");

    // ---------------------------------------------------------------- one Save for the data and the image

    [Fact]
    public async Task Saving_the_form_with_a_file_stores_the_image_and_serves_it_to_customers()
    {
        var setup = await CreateProductAsAdminAsync();
        var bytes = FakeImage(PngSignature);

        var save = await SaveEditFormAsync(setup, ImageFile(bytes), new Dictionary<string, string> { ["Price"] = "12.50" });

        Assert.Equal(HttpStatusCode.Redirect, save.StatusCode);
        var product = await GetProductAsync(setup.ProductId);
        Assert.Equal(12.50m, product.Price);
        var imageId = Assert.NotNull(product.ImageId);
        Assert.Equal([$"products/{setup.ProductId}/{imageId}.png"], await ProductBlobNamesAsync(setup.ProductId));

        using var anonymous = factory.CreateClientWithoutRedirects();
        var image = await anonymous.GetAsync($"/images/products/{setup.ProductId}/{imageId}");
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("image/png", image.Content.Headers.ContentType?.MediaType);
        Assert.Equal(bytes, await image.Content.ReadAsByteArrayAsync());
        Assert.Contains("immutable", image.Headers.CacheControl?.ToString());
        Assert.Equal("nosniff", image.Headers.GetValues("X-Content-Type-Options").Single());

        var details = await anonymous.GetStringAsync($"/Products/Details/{setup.ProductId}");
        Assert.Contains($"/images/products/{setup.ProductId}/{imageId}", details);
    }

    [Fact]
    public async Task A_new_product_and_its_image_are_created_with_one_save()
    {
        using var admin = await factory.CreateAdminClientAsync();
        var categoryId = await factory.CreateCategoryAsync();
        var name = CatalogTestData.Unique("Floor lamp");

        var create = await admin.SubmitMultipartFormAsync(
            "/Admin/Products/Create", "/Admin/Products/Create", NewProductFields(categoryId, name), ImageFile(FakeImage(PngSignature)));

        Assert.Equal(HttpStatusCode.Redirect, create.StatusCode);
        Assert.Equal("/Admin/Products", create.Headers.Location?.OriginalString);
        var product = Assert.IsType<ProductListItemResponse>(await FindProductAsync(name));
        Assert.Equal([$"products/{product.Id}/{product.ImageId}.png"], await ProductBlobNamesAsync(product.Id));
    }

    [Fact]
    public async Task A_chosen_image_survives_a_form_error_and_is_saved_with_the_corrected_form()
    {
        using var admin = await factory.CreateAdminClientAsync();
        var categoryId = await factory.CreateCategoryAsync();
        var name = CatalogTestData.Unique("Desk lamp");

        // Three decimals: only the server's validator says no, so the form comes back.
        var invalid = await admin.SubmitMultipartFormAsync(
            "/Admin/Products/Create", "/Admin/Products/Create", NewProductFields(categoryId, name, price: "9.999"),
            ImageFile(FakeImage(PngSignature)));

        Assert.Equal(HttpStatusCode.OK, invalid.StatusCode);
        var html = await invalid.Content.ReadAsStringAsync();
        var stagedImageId = Guid.Parse(HttpClientExtensions.InputValue(html, "StagedImageId"));
        Assert.Contains($"/Admin/Products/StagedImage/{stagedImageId}", html);
        Assert.Equal([$"temp/{stagedImageId}"], await BlobNamesAsync($"temp/{stagedImageId}"));
        Assert.Null(await FindProductAsync(name));

        // Sent again without the file: the browser forgets it, the hidden field does not.
        var fields = NewProductFields(categoryId, name);
        fields["StagedImageId"] = stagedImageId.ToString();
        var valid = await admin.SubmitMultipartFormAsync("/Admin/Products/Create", "/Admin/Products/Create", fields);

        Assert.Equal(HttpStatusCode.Redirect, valid.StatusCode);
        var product = Assert.IsType<ProductListItemResponse>(await FindProductAsync(name));
        Assert.Equal([$"products/{product.Id}/{product.ImageId}.png"], await ProductBlobNamesAsync(product.Id));
        Assert.Empty(await BlobNamesAsync($"temp/{stagedImageId}"));
    }

    [Fact]
    public async Task An_unknown_staged_image_is_reported_on_the_form_and_dropped_from_it()
    {
        using var admin = await factory.CreateAdminClientAsync();
        var categoryId = await factory.CreateCategoryAsync();
        var name = CatalogTestData.Unique("Desk lamp");
        var fields = NewProductFields(categoryId, name);
        fields["StagedImageId"] = Guid.NewGuid().ToString();

        var response = await admin.SubmitMultipartFormAsync("/Admin/Products/Create", "/Admin/Products/Create", fields);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("The chosen image is no longer available. Please choose it again.", html);
        Assert.Empty(HttpClientExtensions.InputValue(html, "StagedImageId"));
        Assert.Null(await FindProductAsync(name));
    }

    [Fact]
    public async Task Replacing_the_image_deletes_the_old_file_and_retires_the_old_url()
    {
        var setup = await CreateProductAsAdminAsync();
        await SaveEditFormAsync(setup, ImageFile(FakeImage(PngSignature)));
        var firstId = (await GetProductAsync(setup.ProductId)).ImageId;

        // The browser's file name and content type are ignored: the bytes say JPEG.
        await SaveEditFormAsync(setup, ImageFile(FakeImage(JpegSignature), fileName: "photo.png", contentType: "image/png"));

        var secondId = Assert.NotNull((await GetProductAsync(setup.ProductId)).ImageId);
        Assert.NotEqual(firstId, secondId);
        Assert.Equal([$"products/{setup.ProductId}/{secondId}.jpg"], await ProductBlobNamesAsync(setup.ProductId));

        using var anonymous = factory.CreateClientWithoutRedirects();
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"/images/products/{setup.ProductId}/{firstId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync($"/images/products/{setup.ProductId}/{secondId}")).StatusCode);
    }

    [Fact]
    public async Task Ticking_remove_image_deletes_the_file_on_save()
    {
        var setup = await CreateProductAsAdminAsync();
        await SaveEditFormAsync(setup, ImageFile(FakeImage(PngSignature)));
        var imageId = (await GetProductAsync(setup.ProductId)).ImageId;

        var save = await SaveEditFormAsync(setup, changes: new Dictionary<string, string> { ["RemoveImage"] = "true" });

        Assert.Equal(HttpStatusCode.Redirect, save.StatusCode);
        Assert.Null((await GetProductAsync(setup.ProductId)).ImageId);
        Assert.Empty(await ProductBlobNamesAsync(setup.ProductId));
        using var anonymous = factory.CreateClientWithoutRedirects();
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"/images/products/{setup.ProductId}/{imageId}")).StatusCode);
    }

    [Fact]
    public async Task A_stale_form_with_a_new_image_changes_nothing()
    {
        var setup = await CreateProductAsAdminAsync();
        var path = $"/Admin/Products/Edit/{setup.ProductId}";
        var page = await setup.Admin.GetStringAsync(path);
        var oldToken = HttpClientExtensions.InputValue(page, "ConcurrencyToken");
        await SaveEditFormAsync(setup, changes: new Dictionary<string, string> { ["Stock"] = "9" }); // someone else saved

        var stale = await SaveEditFormAsync(
            setup, ImageFile(FakeImage(PngSignature)), new Dictionary<string, string> { ["ConcurrencyToken"] = oldToken });

        Assert.Equal(HttpStatusCode.OK, stale.StatusCode);
        Assert.Null((await GetProductAsync(setup.ProductId)).ImageId);
        Assert.Empty(await ProductBlobNamesAsync(setup.ProductId));
    }

    [Fact]
    public async Task A_file_that_is_not_an_image_is_rejected_even_with_an_image_name()
    {
        var setup = await CreateProductAsAdminAsync();

        var save = await SaveEditFormAsync(setup, ImageFile("<html><script>alert(1)</script></html>"u8.ToArray(), fileName: "evil.png"));

        Assert.Equal(HttpStatusCode.OK, save.StatusCode);
        Assert.Contains("Only JPEG, PNG and WebP images are supported.", await save.Content.ReadAsStringAsync());
        Assert.Null((await GetProductAsync(setup.ProductId)).ImageId);
        Assert.Empty(await ProductBlobNamesAsync(setup.ProductId));
    }

    [Fact]
    public async Task A_file_over_the_size_limit_is_rejected()
    {
        var setup = await CreateProductAsAdminAsync();

        var save = await SaveEditFormAsync(setup, ImageFile(FakeImage(PngSignature, size: 2 * 1024 * 1024 + 1)));

        Assert.Equal(HttpStatusCode.OK, save.StatusCode);
        Assert.Contains("The image cannot be larger than 2 MB.", await save.Content.ReadAsStringAsync());
        Assert.Null((await GetProductAsync(setup.ProductId)).ImageId);
        Assert.Empty(await ProductBlobNamesAsync(setup.ProductId));
    }

    [Fact]
    public async Task Images_of_hidden_products_are_only_served_to_the_admin()
    {
        var setup = await CreateProductAsAdminAsync(active: false);
        await SaveEditFormAsync(setup, ImageFile(FakeImage(PngSignature)));
        var url = $"/images/products/{setup.ProductId}/{(await GetProductAsync(setup.ProductId)).ImageId}";

        using var anonymous = factory.CreateClientWithoutRedirects();
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync(url)).StatusCode);

        var forAdmin = await setup.Admin.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, forAdmin.StatusCode);
        Assert.True(forAdmin.Headers.CacheControl?.Private);
    }

    // ---------------------------------------------------------------- StageImage: the script's call

    [Fact]
    public async Task Staging_returns_an_id_and_a_preview_that_only_the_admin_can_see()
    {
        using var admin = await factory.CreateAdminClientAsync();
        var bytes = FakeImage(PngSignature);

        var stage = await admin.UploadFileAsync("/Admin/Products/Create", "/Admin/Products/StageImage", "image", "lamp.png", bytes, "image/png");

        Assert.Equal(HttpStatusCode.OK, stage.StatusCode);
        var json = await stage.Content.ReadFromJsonAsync<JsonElement>();
        var stagedImageId = json.GetProperty("stagedImageId").GetGuid();
        var previewUrl = json.GetProperty("previewUrl").GetString()!;
        Assert.Equal($"/Admin/Products/StagedImage/{stagedImageId}", previewUrl);
        Assert.Equal([$"temp/{stagedImageId}"], await BlobNamesAsync($"temp/{stagedImageId}"));

        var preview = await admin.GetAsync(previewUrl);
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        Assert.Equal("image/png", preview.Content.Headers.ContentType?.MediaType);
        Assert.True(preview.Headers.CacheControl?.NoStore);
        Assert.Equal(bytes, await preview.Content.ReadAsByteArrayAsync());

        using var anonymous = factory.CreateClientWithoutRedirects();
        Assert.NotEqual(HttpStatusCode.OK, (await anonymous.GetAsync(previewUrl)).StatusCode);
    }

    [Fact]
    public async Task Staging_a_file_that_is_not_an_image_answers_with_the_reason()
    {
        using var admin = await factory.CreateAdminClientAsync();

        var stage = await admin.UploadFileAsync(
            "/Admin/Products/Create", "/Admin/Products/StageImage", "image", "evil.png", "<html>"u8.ToArray(), "image/png");

        Assert.Equal(HttpStatusCode.BadRequest, stage.StatusCode);
        var json = await stage.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Only JPEG, PNG and WebP images are supported.", json.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Only_the_admin_can_stage()
    {
        using var anonymous = factory.CreateClientWithoutRedirects();
        using var form = new MultipartFormDataContent { { new ByteArrayContent(FakeImage(PngSignature)), "image", "photo.png" } };

        // No login (and no anti-forgery token): the file never reaches the service.
        var stage = await anonymous.PostAsync("/Admin/Products/StageImage", form);

        Assert.NotEqual(HttpStatusCode.OK, stage.StatusCode);
    }
}
