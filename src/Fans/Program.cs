using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using AtlasControl.Core;
using Microsoft.Win32;

namespace AtlasControl.Fans;

/// <summary>The fan service. It only runs while the app asks for own fan speeds, and stops by itself after that.</summary>
/// <remarks>The app can ask for nothing but a curve. The least speeds, full speed when hot, and the way back to automatic are decided here.</remarks>
internal static class Program
{
    [StructLayout(LayoutKind.Sequential)] private unsafe struct Entry { public char* Name; public delegate* unmanaged<uint, char**, void> Main; }
    [StructLayout(LayoutKind.Sequential)] private struct State { public uint Type, Current, Accepts, Exit, Specific, Checkpoint, Wait; }
    [StructLayout(LayoutKind.Sequential)] private struct Setting { public Guid Which; public uint Length; public uint Value; }
    [DllImport("advapi32")] private static extern unsafe int StartServiceCtrlDispatcherW(Entry* table);
    [DllImport("advapi32")] private static extern unsafe nint RegisterServiceCtrlHandlerExW(char* name, delegate* unmanaged<uint, uint, nint, nint, uint> handler, nint context);
    [DllImport("advapi32")] private static extern int SetServiceStatus(nint service, ref State state);
    [DllImport("user32")] private static extern nint RegisterPowerSettingNotification(nint service, in Guid setting, uint flags);

    private const string Key = @"SOFTWARE\AtlasControl", Mark = "FansHeld";
    // The screen: 0 is off
    private static readonly Guid Display = new("6FE69556-704A-47A0-8F24-C28D936FDA47");
    private static readonly CancellationTokenSource End = new();
    private static readonly Lock Turn = new();
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static FanHold _hold = null!;
    private static bool _allowed, _asleep, _dark;
    private static nint _service;

    private static double Now => Clock.Elapsed.TotalSeconds;

    public static unsafe int Main()
    {
        fixed (char* name = FanTalk.Service)
        {
            var table = stackalloc Entry[2];
            table[0] = new() { Name = name, Main = &Run };
            table[1] = default;
            return StartServiceCtrlDispatcherW(table) != 0 ? 0 : 1;
        }
    }

    [UnmanagedCallersOnly]
    private static unsafe void Run(uint count, char** words)
    {
        fixed (char* name = FanTalk.Service) _service = RegisterServiceCtrlHandlerExW(name, &Control, 0);
        Tell(2);
        try
        {
            _hold = new(new FanDevice(), Note, _ => { });
            using (var bios = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS"))
                _allowed = $"{bios?.GetValue("SystemProductName")}".Contains("PA08-I51", StringComparison.OrdinalIgnoreCase) && PowerCommand.IsKnownBios($"{bios?.GetValue("BIOSVersion")}".Trim());
            using (var key = Registry.LocalMachine.OpenSubKey(Key))
                if (_allowed && key?.GetValue(Mark) is not null) lock (Turn) _hold.Recover();
            RegisterPowerSettingNotification(_service, Display, 1);
            Tell(4);
            using var steps = new Timer(_ => Step(), null, 1000, 1000);
            Listen().GetAwaiter().GetResult();
        }
        catch (Exception) { }
        for (var i = 0; i < 5; i++)
        {
            lock (Turn) _hold?.Stop();
            if (_hold?.Holding != true) break;
            Thread.Sleep(500);
        }
        Tell(1);
    }

    private static void Step()
    {
        // A slow step is not followed by a second one at the same time.
        if (!Turn.TryEnter()) return;
        // Stop does nothing once the fans are really automatic again.
        try { if (_asleep || _dark) _hold.Stop(); else _hold.Step(Now); }
        finally { Turn.Exit(); }
    }

    private static async Task Listen()
    {
        // People at this computer, but nobody over the network.
        var rights = new PipeSecurity();
        rights.SetSecurityDescriptorSddlForm("D:(D;;GA;;;NU)(A;;GA;;;SY)(A;;GA;;;BA)(A;;GRGW;;;IU)");
        using var pipe = NamedPipeServerStreamAcl.Create(FanTalk.Pipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 64, 64, rights);
        var request = new byte[FanTalk.RequestLength];
        while (!End.IsCancellationRequested)
        {
            // Nobody wants anything: stop, and use no memory.
            using (var idle = CancellationTokenSource.CreateLinkedTokenSource(End.Token))
            {
                idle.CancelAfter(20000);
                try { await pipe.WaitForConnectionAsync(idle.Token); }
                catch (OperationCanceledException) when (!_hold.Holding || End.IsCancellationRequested) { return; }
                catch (OperationCanceledException) { continue; }
                catch (IOException) { pipe.Disconnect(); continue; }
            }
            try
            {
                while (true)
                {
                    using var silence = CancellationTokenSource.CreateLinkedTokenSource(End.Token);
                    silence.CancelAfter(TimeSpan.FromSeconds(FanHold.Silence));
                    await pipe.ReadExactlyAsync(request, silence.Token);
                    if (FanTalk.Read(request) is not { } wish) break;
                    FanStatus status;
                    lock (Turn)
                    {
                        if (_allowed) _hold.Want(wish.Points, wish.Afresh, Now);
                        status = _allowed ? _hold.Status : new(false, FanProblem.NotThisDevice, 0, 0);
                    }
                    await pipe.WriteAsync(FanTalk.Answer(status), silence.Token);
                }
            }
            catch (Exception e) when (e is IOException or OperationCanceledException) { }
            // The app is gone, or says nothing.
            lock (Turn) _hold.Stop();
            pipe.Disconnect();
        }
    }

    private static void Note(bool held)
    {
        using var key = Registry.LocalMachine.CreateSubKey(Key);
        if (held) { key.SetValue(Mark, 1); key.Flush(); }
        else key.DeleteValue(Mark, false);
    }

    [UnmanagedCallersOnly]
    private static unsafe uint Control(uint what, uint kind, nint data, nint context)
    {
        switch (what)
        {
            // Stop, and Windows shutting down
            case 1 or 5:
                Tell(3);
                lock (Turn) _hold?.Stop();
                End.Cancel();
                return 0;
            case 13:
                // 4 is going to sleep, 7 and 18 are waking up
                if (kind == 4) Rest(ref _asleep, true);
                else if (kind is 7 or 18) Rest(ref _asleep, false);
                // With the screen off, this device sleeps without saying so.
                else if (kind == 0x8013 && data != 0 && ((Setting*)data)->Which == Display) Rest(ref _dark, ((Setting*)data)->Value == 0);
                return 0;
            case 4: return 0;
            default: return 120;
        }
    }

    private static void Rest(ref bool which, bool now)
    {
        lock (Turn)
        {
            which = now;
            if (now) _hold?.Stop();
        }
    }

    private static void Tell(uint state)
    {
        // Running: takes stop, shutdown and news about power
        var s = new State { Type = 0x10, Current = state, Accepts = state == 4 ? 0x45u : 0, Wait = state is 2 or 3 ? 5000u : 0 };
        SetServiceStatus(_service, ref s);
    }
}
