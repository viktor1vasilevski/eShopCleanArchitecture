using System.ComponentModel.DataAnnotations;

namespace eShopMonolith.Web.Models.Profile;

public sealed class DeleteAccountViewModel
{
    [Required(ErrorMessage = "Enter your password to confirm.")]
    [DataType(DataType.Password)]
    [Display(Name = "Password")]
    public string? Password { get; set; }
}
