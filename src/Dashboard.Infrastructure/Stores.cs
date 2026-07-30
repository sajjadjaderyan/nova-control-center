using System.Text.Json;
using Dashboard.Core;
using Microsoft.Extensions.Hosting;
namespace Dashboard.Infrastructure;
public sealed class JsonNoteStore(IHostEnvironment env) : INoteStore
{
 private readonly SemaphoreSlim gate = new(1,1); private string FilePath => Path.Combine(env.ContentRootPath,"data","notes.json");
 public async Task<IReadOnlyList<Note>> GetAllAsync(CancellationToken ct) { await gate.WaitAsync(ct); try { if (!File.Exists(FilePath)) return []; return JsonSerializer.Deserialize<List<Note>>(await File.ReadAllTextAsync(FilePath,ct)) ?? []; } finally { gate.Release(); } }
 public async Task<Note> SaveAsync(Note note,CancellationToken ct) { await gate.WaitAsync(ct); try { Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!); var list=(await GetUnsafe()) .Where(x=>x.Id!=note.Id).Append(note).OrderByDescending(x=>x.UpdatedAt).ToList(); await File.WriteAllTextAsync(FilePath,JsonSerializer.Serialize(list,new JsonSerializerOptions{WriteIndented=true}),ct); return note; } finally { gate.Release(); } }
 public async Task<bool> DeleteAsync(Guid id,CancellationToken ct) { await gate.WaitAsync(ct); try { var list=(await GetUnsafe()).Where(x=>x.Id!=id).ToList(); if (!File.Exists(FilePath) || list.Count==(await GetUnsafe()).Count) return false; await File.WriteAllTextAsync(FilePath,JsonSerializer.Serialize(list),ct); return true; } finally { gate.Release(); } }
 private async Task<List<Note>> GetUnsafe()=>!File.Exists(FilePath)?[]:(JsonSerializer.Deserialize<List<Note>>(await File.ReadAllTextAsync(FilePath))??[]);
}
