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

    public const string QuantityNotPositive = "Quantity.NotPositive";
    public const string QuantityTooLarge = "Quantity.TooLarge";

    public const string BasketCustomerRequired = "Basket.CustomerRequired";
    public const string BasketProductRequired = "Basket.ProductRequired";
    public const string BasketProductNotAvailable = "Basket.ProductNotAvailable";
    public const string BasketTooManyLines = "Basket.TooManyLines";
    public const string BasketItemNotFound = "Basket.ItemNotFound";

    public const string AddressFieldRequired = "Address.FieldRequired";
    public const string AddressFieldTooLong = "Address.FieldTooLong";

    public const string OrderNumberRequired = "Order.NumberRequired";
    public const string OrderCustomerRequired = "Order.CustomerRequired";
    public const string OrderEmpty = "Order.Empty";
    public const string OrderLineInvalid = "Order.LineInvalid";
    public const string OrderProductNotAvailable = "Order.ProductNotAvailable";
    public const string OrderInvalidTransition = "Order.InvalidTransition";
    public const string OrderStillOpen = "Order.StillOpen";

    public const string PaymentInvalidTransition = "Payment.InvalidTransition";
    public const string PaymentTooManyDeclinedCards = "Payment.TooManyDeclinedCards";

    public const string DiscountNameRequired = "Discount.NameRequired";
    public const string DiscountNameTooLong = "Discount.NameTooLong";
    public const string DiscountTypeInvalid = "Discount.TypeInvalid";
    public const string DiscountValueInvalid = "Discount.ValueInvalid";
    public const string DiscountTargetRequired = "Discount.TargetRequired";
    public const string DiscountDatesInvalid = "Discount.DatesInvalid";

    public const string AssistantUsageCustomerRequired = "Assistant.CustomerRequired";
    public const string AssistantDailyLimitReached = "Assistant.DailyLimitReached";
    public const string AssistantNothingToGiveBack = "Assistant.NothingToGiveBack";
}
