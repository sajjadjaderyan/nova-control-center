using System.Collections.Concurrent;
using System.Security.Cryptography;
namespace Dashboard.Api;
public sealed class AdminSessionStore { readonly ConcurrentDictionary<string,int> sessions=new(); public string Create(int userId){var token=Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));sessions[token]=userId;return token;} public bool TryGet(string? header,out int userId){userId=0;if(string.IsNullOrWhiteSpace(header)||!header.StartsWith("Bearer "))return false;return sessions.TryGetValue(header[7..].Trim(),out userId);} public void Remove(string? header){if(header?.StartsWith("Bearer ")==true)sessions.TryRemove(header[7..].Trim(),out _);} }
