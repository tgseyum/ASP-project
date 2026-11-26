using System.ComponentModel.DataAnnotations;

namespace myproject.Models
{
    public class UserAccount
    {
[Required]
[StringLength(30)]
public string Role { get; set; } = "Student";

[StringLength(200)]
public string? GoogleSubject { get; set; }

[StringLength(30)]
public string? AuthenticationProvider { get; set; }

public UserProfile? Profile { get; set; }
    }
}
