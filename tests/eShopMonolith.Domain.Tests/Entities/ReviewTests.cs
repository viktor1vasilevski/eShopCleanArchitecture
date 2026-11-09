using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Domain.Tests.Entities;

public sealed class ReviewTests
{
    private static readonly Category Lamps = Category.Create("Lamps", null);
    private static readonly Customer Ana = Customer.Create("user-1", "Ana");

    private static Product ActiveProduct() => Product.Create("Lamp", null, 10m, 1, Lamps);

    private static Review NewReview() => Review.Create(ActiveProduct(), Ana, 4, " Nice ", " Works well ");

    [Fact]
    public void A_new_review_is_pending_and_points_to_product_and_customer()
    {
        var product = ActiveProduct();

        var review = Review.Create(product, Ana, 4, " Nice ", " Works well ");

        Assert.Equal(ReviewStatus.Pending, review.Status);
        Assert.False(review.IsPublic);
        Assert.Same(product, review.Product);
        Assert.Equal(product.Id, review.ProductId);
        Assert.Same(Ana, review.Customer);
        Assert.Equal(Ana.Id, review.CustomerId);
        Assert.Equal("Nice", review.Title);
        Assert.Equal("Works well", review.Text);
    }

    [Fact]
    public void A_hidden_product_cannot_be_reviewed()
    {
        var product = ActiveProduct();
        product.Deactivate();

        var exception = Assert.Throws<DomainException>(() => Review.Create(product, Ana, 4, null, "Text"));

        Assert.Equal(DomainErrorCodes.ReviewProductNotAvailable, exception.Code);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public void Rating_must_be_one_to_five(int rating)
    {
        var exception = Assert.Throws<DomainException>(() => Review.Create(ActiveProduct(), Ana, rating, null, "Text"));

        Assert.Equal(DomainErrorCodes.RatingOutOfRange, exception.Code);
    }

    [Fact]
    public void Text_is_required()
    {
        var exception = Assert.Throws<DomainException>(() => Review.Create(ActiveProduct(), Ana, 3, null, "   "));

        Assert.Equal(DomainErrorCodes.ReviewTextRequired, exception.Code);
    }

    [Fact]
    public void Approve_makes_it_public()
    {
        var review = NewReview();

        review.Approve();

        Assert.True(review.IsPublic);
    }

    [Fact]
    public void Approving_twice_is_not_allowed()
    {
        var review = NewReview();
        review.Approve();

        Assert.Equal(DomainErrorCodes.ReviewAlreadyApproved, Assert.Throws<DomainException>(review.Approve).Code);
    }

    [Fact]
    public void Reject_keeps_the_reason_and_approve_clears_it()
    {
        var review = NewReview();

        review.Reject(" Off topic ");
        Assert.Equal(ReviewStatus.Rejected, review.Status);
        Assert.Equal("Off topic", review.RejectionReason);

        review.Approve();
        Assert.Null(review.RejectionReason);
    }

    [Fact]
    public void Rejecting_twice_is_not_allowed()
    {
        var review = NewReview();
        review.Reject(null);

        Assert.Equal(DomainErrorCodes.ReviewAlreadyRejected, Assert.Throws<DomainException>(() => review.Reject(null)).Code);
    }

    [Fact]
    public void Editing_an_approved_review_sends_it_back_to_moderation()
    {
        var review = NewReview();
        review.Approve();

        review.Edit(2, null, "Changed my mind");

        Assert.Equal(ReviewStatus.Pending, review.Status);
        Assert.Equal(2, review.Rating.Value);
    }
}

public sealed class CustomerTests
{
    [Fact]
    public void Create_needs_a_user_and_normalises_the_name()
    {
        var customer = Customer.Create("user-1", "  Ana   Petrova ");

        Assert.Equal("user-1", customer.UserId);
        Assert.Equal("Ana Petrova", customer.DisplayName.Value);
        Assert.Equal(DomainErrorCodes.CustomerUserRequired, Assert.Throws<DomainException>(() => Customer.Create(" ", "Ana")).Code);
    }

    [Theory]
    [InlineData("", DomainErrorCodes.DisplayNameRequired)]
    [InlineData("A", DomainErrorCodes.DisplayNameTooShort)]
    public void Invalid_display_names_are_rejected(string name, string expectedCode)
    {
        Assert.Equal(expectedCode, Assert.Throws<DomainException>(() => Customer.Create("user-1", name)).Code);
    }

    [Fact]
    public void Too_long_display_name_is_rejected()
    {
        var exception = Assert.Throws<DomainException>(() => DisplayName.Create(new string('a', DisplayName.MaxLength + 1)));

        Assert.Equal(DomainErrorCodes.DisplayNameTooLong, exception.Code);
    }

    [Fact]
    public void Rename_replaces_the_display_name()
    {
        var customer = Customer.Create("user-1", "Ana");

        customer.Rename("Ana P.");

        Assert.Equal("Ana P.", customer.DisplayName.Value);
    }
}
