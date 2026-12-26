using System.Runtime.InteropServices;
using AtlasControl.Core;

// Windows starts this instead of Acer's launcher, while the switch in Atlas Control is on.
// A short press of the Predator button is left to Atlas Control, if that runs. Everything else goes on to Acer's launcher.
var arguments = LauncherCall.Arguments(Environment.CommandLine);
var runs = Mutex.TryOpenExisting(LauncherCall.RunningName, out var mutex);
mutex?.Dispose();
if (LauncherCall.Skip(arguments, runs)) return 0;

var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PredatorHandheld", "Prerequisites", LauncherCall.FileName);
var line = Marshal.StringToHGlobalUni($"\"{file}\"{(arguments.Length > 0 ? " " + arguments : "")}");
var start = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>() };
// Started for debugging, Windows doesn't send it back to this program. It is let go at once.
const uint debugOnlyThisProcess = 2;
if (!CreateProcessW(file, line, 0, 0, false, debugOnlyThisProcess, 0, Path.GetDirectoryName(file)!, ref start, out var process)) return Marshal.GetLastPInvokeError();
DebugSetProcessKillOnExit(false);
return DebugActiveProcessStop(process.ProcessId) ? 0 : 1;

[DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
static extern bool CreateProcessW(string file, nint line, nint process, nint thread, bool inherit, uint flags, nint environment, string folder, ref StartupInfo start, out ProcessInfo info);
[DllImport("kernel32")] static extern bool DebugSetProcessKillOnExit(bool kill);
[DllImport("kernel32")] static extern bool DebugActiveProcessStop(uint process);

[StructLayout(LayoutKind.Sequential)]
internal struct StartupInfo { public int Size; public nint A, B, C; public int X, Y, W, H, CharsX, CharsY, Fill, Flags; public short Show, Extra; public nint D, In, Out, Error; }

[StructLayout(LayoutKind.Sequential)]
internal struct ProcessInfo { public nint Process, Thread; public uint ProcessId, ThreadId; }
