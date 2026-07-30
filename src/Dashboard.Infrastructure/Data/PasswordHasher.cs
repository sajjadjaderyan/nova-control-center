using System.Security.Cryptography;
namespace Dashboard.Infrastructure.Data;
public interface IPasswordHasher { string Hash(string password); bool Verify(string password,string encoded); }
public sealed class Pbkdf2PasswordHasher : IPasswordHasher
{ public string Hash(string password){var salt=RandomNumberGenerator.GetBytes(16);var key=Rfc2898DeriveBytes.Pbkdf2(password,salt,120000,HashAlgorithmName.SHA256,32);return $"pbkdf2$120000${Convert.ToBase64String(salt)}${Convert.ToBase64String(key)}";} public bool Verify(string password,string encoded){try{var p=encoded.Split('$');if(p.Length!=4||p[0]!="pbkdf2")return false;var salt=Convert.FromBase64String(p[2]);var expected=Convert.FromBase64String(p[3]);var actual=Rfc2898DeriveBytes.Pbkdf2(password,salt,int.Parse(p[1]),HashAlgorithmName.SHA256,expected.Length);return CryptographicOperations.FixedTimeEquals(actual,expected);}catch{return false;}} }
