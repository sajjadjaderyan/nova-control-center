using System.Runtime.InteropServices;
using Dashboard.Core;
namespace Dashboard.Infrastructure;
public sealed class VirtualHidService : IVirtualHidService, IDisposable
{
 readonly HashSet<string> keys=new(StringComparer.OrdinalIgnoreCase);readonly HashSet<string> buttons=new(StringComparer.OrdinalIgnoreCase);readonly object gate=new();
 public Task MoveMouseAsync(int dx,int dy,CancellationToken ct){Send(new INPUT{type=0,mi=new MOUSEINPUT{dx=Math.Clamp(dx,-500,500),dy=Math.Clamp(dy,-500,500),dwFlags=0x0001}});return Task.CompletedTask;}
 public Task MouseButtonAsync(string button,bool pressed,CancellationToken ct){var flag=button.ToLowerInvariant() switch{"left"=>(pressed?0x0002u:0x0004u),"right"=>(pressed?0x0008u:0x0010u),"middle"=>(pressed?0x0020u:0x0040u),_=>throw new ArgumentException("Unsupported mouse button.")};lock(gate){if(pressed)buttons.Add(button);else buttons.Remove(button);}Send(new INPUT{type=0,mi=new MOUSEINPUT{dwFlags=flag}});return Task.CompletedTask;}
 public Task ScrollAsync(int amount,CancellationToken ct){Send(new INPUT{type=0,mi=new MOUSEINPUT{mouseData=(uint)Math.Clamp(amount,-10,10)*120,dwFlags=0x0800}});return Task.CompletedTask;}
 public Task KeyAsync(string key,bool pressed,CancellationToken ct){var vk=KeyCode(key);lock(gate){if(pressed)keys.Add(key);else keys.Remove(key);}Send(new INPUT{type=1,ki=new KEYBDINPUT{wVk=vk,dwFlags=pressed?0u:0x0002u}});return Task.CompletedTask;}
 public Task ReleaseAllAsync(CancellationToken ct){lock(gate){foreach(var b in buttons)try{MouseButtonAsync(b,false,ct).GetAwaiter().GetResult();}catch{}foreach(var k in keys)try{KeyAsync(k,false,ct).GetAwaiter().GetResult();}catch{}buttons.Clear();keys.Clear();}return Task.CompletedTask;}
 static ushort KeyCode(string key){if(key.Length==1){char c=char.ToUpperInvariant(key[0]);if(c>='A'&&c<='Z'||c>='0'&&c<='9')return c;}return key.ToLowerInvariant() switch{"space"=>0x20,"enter"=>0x0D,"backspace"=>0x08,"tab"=>0x09,"escape" or "esc"=>0x1B,"shift"=>0x10,"ctrl"=>0x11,"alt"=>0x12,"win"=>0x5B,"left"=>0x25,"up"=>0x26,"right"=>0x27,"down"=>0x28,"insert"=>0x2D,"delete"=>0x2E,"home"=>0x24,"end"=>0x23,"page up"=>0x21,"page down"=>0x22,"f1"=>0x70,"f2"=>0x71,"f3"=>0x72,"f4"=>0x73,"f5"=>0x74,"f6"=>0x75,"f7"=>0x76,"f8"=>0x77,"f9"=>0x78,"f10"=>0x79,"f11"=>0x7A,"f12"=>0x7B,";"=>0xBA,"'"=>0xDE,"["=>0xDB,"]"=>0xDD,"\\"=>0xDC,","=>0xBC,"."=>0xBE,"/"=>0xBF,"-"=>0xBD,"="=>0xBB,"`"=>0xC0,_=>throw new ArgumentException("Unsupported key.")};}
 static void Send(INPUT input){if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException("Virtual input requires Windows.");if(SendInput(1,ref input,Marshal.SizeOf<INPUT>())!=1)throw new InvalidOperationException("Windows rejected the input event.");}
 public void Dispose(){ReleaseAllAsync(CancellationToken.None).GetAwaiter().GetResult();}
 [StructLayout(LayoutKind.Explicit)]struct INPUT{[FieldOffset(0)]public uint type;[FieldOffset(8)]public MOUSEINPUT mi;[FieldOffset(8)]public KEYBDINPUT ki;}
 [StructLayout(LayoutKind.Sequential)]struct MOUSEINPUT{public int dx,dy;public uint mouseData,dwFlags,time;public UIntPtr dwExtraInfo;}
 [StructLayout(LayoutKind.Sequential)]struct KEYBDINPUT{public ushort wVk,wScan;public uint dwFlags,time;public UIntPtr dwExtraInfo;}
 [DllImport("user32.dll",SetLastError=true)]static extern uint SendInput(uint n,ref INPUT inputs,int size);
}
