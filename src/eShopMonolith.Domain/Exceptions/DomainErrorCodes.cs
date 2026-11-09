namespace eShopMonolith.Domain.Exceptions;

/// <summary>Codes carried by <see cref="DomainException"/>. Kept in one place so they stay unique.</summary>
public static class DomainErrorCodes
{
    public const string CategoryNameRequired = "Category.NameRequired";
    public const string CategoryNameTooLong = "Category.NameTooLong";
    public const string CategoryDescriptionTooLong = "Category.DescriptionTooLong";

    public const string ProductNameRequired = "Product.NameRequired";
    public const string ProductNameTooLong = "Product.NameTooLong";
    public const string ProductDescriptionTooLong = "Product.DescriptionTooLong";
    public const string ProductCategoryRequired = "Product.CategoryRequired";

    public const string PriceNotPositive = "Price.NotPositive";
    public const string PriceTooHigh = "Price.TooHigh";
    public const string PriceTooManyDecimals = "Price.TooManyDecimals";

    public const string StockNegative = "Stock.Negative";
    public const string StockTooLarge = "Stock.TooLarge";
    public const string StockQuantityNotPositive = "Stock.QuantityNotPositive";
    public const string StockInsufficient = "Stock.Insufficient";

    public const string ProductImageProductRequired = "ProductImage.ProductRequired";
    public const string ProductImageFormatNotSupported = "ProductImage.FormatNotSupported";
    public const string ProductImageEmpty = "ProductImage.Empty";
    public const string ProductImageTooLarge = "ProductImage.TooLarge";

    public const string DisplayNameRequired = "DisplayName.Required";
    public const string DisplayNameTooShort = "DisplayName.TooShort";
    public const string DisplayNameTooLong = "DisplayName.TooLong";

    public const string CustomerUserRequired = "Customer.UserRequired";

    public const string RatingOutOfRange = "Rating.OutOfRange";

    public const string ReviewProductRequired = "Review.ProductRequired";
    public const string ReviewProductNotAvailable = "Review.ProductNotAvailable";
    public const string ReviewCustomerRequired = "Review.CustomerRequired";
    public const string ReviewTitleTooLong = "Review.TitleTooLong";
    public const string ReviewTextRequired = "Review.TextRequired";
    public const string ReviewTextTooLong = "Review.TextTooLong";
    public const string ReviewRejectionReasonTooLong = "Review.RejectionReasonTooLong";
    public const string ReviewAlreadyApproved = "Review.AlreadyApproved";
    public const string ReviewAlreadyRejected = "Review.AlreadyRejected";
}
