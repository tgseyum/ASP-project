using System.ComponentModel.DataAnnotations;

namespace myproject.Models;

public class UserProfile
{
    public int Id { get; set; }

    public int UserAccountId { get; set; }

    [Required]
    [StringLength(50)]
    public string FirstName { get; set; } = string.Empty;

    [Required]
    [StringLength(50)]
    public string LastName { get; set; } = string.Empty;

    [Phone]
    [StringLength(25)]
    public string? PhoneNumber { get; set; }

    [StringLength(500)]
    public string? Biography { get; set; }

    public LoginAccount? UserAccount { get; set; }
}