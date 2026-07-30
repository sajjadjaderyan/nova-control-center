namespace Dashboard.Api;
public sealed record NoteRequest(Guid? Id,string Title,string Content);
public sealed record AudioRequest(int Volume);
public sealed record MuteRequest(bool Muted);
public sealed record LoginRequest(string Username,string Password,bool RememberMe=false,string? ReturnUrl=null);
public sealed record AdminUserRequest(int? Id,string Username,string DisplayName,string? Password,bool IsActive,string Role);
public sealed record RoleRequest(string Name);
public sealed record AssignRoleRequest(int UserId,int RoleId);
public sealed record StartupRequest(bool Enabled);
public sealed record ApplicationSettingRequest(string Key,string Value);
public sealed record RegisterRequest(string Username,string DisplayName,string Password,string ConfirmPassword,bool RememberMe=false);
public sealed record MouseMoveRequest(int Dx,int Dy);
public sealed record MouseButtonRequest(string Button,bool Pressed);
public sealed record ScrollRequest(int Amount);
public sealed record KeyRequest(string Key,bool Pressed);
public static class AuthHelpers { public static DateTimeOffset? GetSessionExpiry(Dashboard.Infrastructure.Data.ApplicationSettingEntity? setting,bool remember){if(setting?.Value=="never")return null;if(int.TryParse(setting?.Value,out var minutes))return DateTimeOffset.UtcNow+TimeSpan.FromMinutes(minutes);return null;} }
