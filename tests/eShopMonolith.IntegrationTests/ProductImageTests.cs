using System.Net;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Infrastructure.Options;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace eShopMonolith.IntegrationTests;

/// <summary>Product images end to end: admin pages → Blob Storage (Azurite) → served by the app.</summary>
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

    private async Task<(HttpClient Admin, Guid ProductId)> CreateProductAsAdminAsync(bool active = true)
    {
        var categoryId = await factory.CreateCategoryAsync();
        var productId = await factory.CreateProductAsync(categoryId, CatalogTestData.Unique("Lamp"), active: active);
        return (await factory.CreateAdminClientAsync(), productId);
    }

    private static Task<HttpResponseMessage> UploadAsync(
        HttpClient admin, Guid productId, byte[] content, string fileName = "photo.png", string contentType = "image/png") =>
        admin.UploadFileAsync($"/Admin/Products/Edit/{productId}", $"/Admin/Products/UploadImage/{productId}", "image", fileName, content, contentType);

    private async Task<ProductResponse> GetProductAsync(Guid id) =>
        (await factory.WithServiceAsync<IProductService, Result<ProductResponse>>(s => s.GetByIdAsync(id))).Value;

    private async Task<List<string>> BlobNamesAsync(Guid productId)
    {
        var options = factory.Services.GetRequiredService<IOptions<BlobStorageOptions>>().Value;
        var container = factory.Services.GetRequiredService<BlobServiceClient>().GetBlobContainerClient(options.ContainerName);
        var names = new List<string>();
        if (!await container.ExistsAsync())
            return names;

        await foreach (var blob in container.GetBlobsAsync(BlobTraits.None, BlobStates.None, $"products/{productId}/", default))
            names.Add(blob.Name);
        return names;
    }

    [Fact]
    public async Task Uploaded_image_is_stored_and_served_to_customers()
    {
        var (admin, productId) = await CreateProductAsAdminAsync();
        var bytes = FakeImage(PngSignature);

        var upload = await UploadAsync(admin, productId, bytes);

        Assert.Equal(HttpStatusCode.Redirect, upload.StatusCode);
        var imageId = Assert.NotNull((await GetProductAsync(productId)).ImageId);
        Assert.Equal([$"products/{productId}/{imageId}.png"], await BlobNamesAsync(productId));

        using var anonymous = factory.CreateClientWithoutRedirects();
        var image = await anonymous.GetAsync($"/images/products/{productId}/{imageId}");
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("image/png", image.Content.Headers.ContentType?.MediaType);
        Assert.Equal(bytes, await image.Content.ReadAsByteArrayAsync());
        Assert.Contains("immutable", image.Headers.CacheControl?.ToString());
        Assert.Equal("nosniff", image.Headers.GetValues("X-Content-Type-Options").Single());

        var details = await anonymous.GetStringAsync($"/Products/Details/{productId}");
        Assert.Contains($"/images/products/{productId}/{imageId}", details);
    }

    [Fact]
    public async Task Replacing_the_image_deletes_the_old_file_and_retires_the_old_url()
    {
        var (admin, productId) = await CreateProductAsAdminAsync();
        await UploadAsync(admin, productId, FakeImage(PngSignature));
        var firstId = (await GetProductAsync(productId)).ImageId;

        // The browser's file name and content type are ignored: the bytes say JPEG.
        await UploadAsync(admin, productId, FakeImage(JpegSignature), fileName: "photo.png", contentType: "image/png");

        var secondId = Assert.NotNull((await GetProductAsync(productId)).ImageId);
        Assert.NotEqual(firstId, secondId);
        Assert.Equal([$"products/{productId}/{secondId}.jpg"], await BlobNamesAsync(productId));

        using var anonymous = factory.CreateClientWithoutRedirects();
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"/images/products/{productId}/{firstId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync($"/images/products/{productId}/{secondId}")).StatusCode);
    }

    [Fact]
    public async Task Removing_the_image_deletes_the_file()
    {
        var (admin, productId) = await CreateProductAsAdminAsync();
        await UploadAsync(admin, productId, FakeImage(PngSignature));
        var imageId = (await GetProductAsync(productId)).ImageId;

        var remove = await admin.SubmitFormAsync(
            $"/Admin/Products/Edit/{productId}", $"/Admin/Products/RemoveImage/{productId}", new Dictionary<string, string>());

        Assert.Equal(HttpStatusCode.Redirect, remove.StatusCode);
        Assert.Null((await GetProductAsync(productId)).ImageId);
        Assert.Empty(await BlobNamesAsync(productId));
        using var anonymous = factory.CreateClientWithoutRedirects();
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"/images/products/{productId}/{imageId}")).StatusCode);
    }

    [Fact]
    public async Task A_file_that_is_not_an_image_is_rejected_even_with_an_image_name()
    {
        var (admin, productId) = await CreateProductAsAdminAsync();

        await UploadAsync(admin, productId, "<html><script>alert(1)</script></html>"u8.ToArray(), fileName: "evil.png");

        Assert.Null((await GetProductAsync(productId)).ImageId);
        Assert.Empty(await BlobNamesAsync(productId));
        Assert.Contains("Only JPEG, PNG and WebP images are supported.", await admin.GetStringAsync($"/Admin/Products/Edit/{productId}"));
    }

    [Fact]
    public async Task A_file_over_the_size_limit_is_rejected()
    {
        var (admin, productId) = await CreateProductAsAdminAsync();

        await UploadAsync(admin, productId, FakeImage(PngSignature, size: 2 * 1024 * 1024 + 1));

        Assert.Null((await GetProductAsync(productId)).ImageId);
        Assert.Empty(await BlobNamesAsync(productId));
        Assert.Contains("The image cannot be larger than 2 MB.", await admin.GetStringAsync($"/Admin/Products/Edit/{productId}"));
    }

    [Fact]
    public async Task Images_of_hidden_products_are_only_served_to_the_admin()
    {
        var (admin, productId) = await CreateProductAsAdminAsync(active: false);
        await UploadAsync(admin, productId, FakeImage(PngSignature));
        var url = $"/images/products/{productId}/{(await GetProductAsync(productId)).ImageId}";

        using var anonymous = factory.CreateClientWithoutRedirects();
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync(url)).StatusCode);

        var forAdmin = await admin.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, forAdmin.StatusCode);
        Assert.True(forAdmin.Headers.CacheControl?.Private);
    }

    [Fact]
    public async Task Only_the_admin_can_upload()
    {
        var (_, productId) = await CreateProductAsAdminAsync();
        using var anonymous = factory.CreateClientWithoutRedirects();
        using var form = new MultipartFormDataContent { { new ByteArrayContent(FakeImage(PngSignature)), "image", "photo.png" } };

        // No login (and no anti-forgery token): the upload never reaches the service.
        await anonymous.PostAsync($"/Admin/Products/UploadImage/{productId}", form);

        Assert.Null((await GetProductAsync(productId)).ImageId);
        Assert.Empty(await BlobNamesAsync(productId));
    }
}
