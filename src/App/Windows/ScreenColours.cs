using System.ComponentModel;
using System.Runtime.InteropServices;
using AtlasControl.Core;

namespace AtlasControl.Windows;

/// <summary>Reads a few lines of the main screen from Windows (Desktop Duplication). Nothing goes into games, and nothing is stored.</summary>
internal sealed unsafe class ScreenColours : IDisposable
{
    private nint _device, _context, _copy, _lines;
    private bool _holds;
    private int _width, _height, _turned, _rows;

    public string Name { get; private set; } = "";

    public ScreenColours()
    {
        nint factory = 0, card = 0, output = 0, one = 0;
        try
        {
            var id = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
            Check(CreateDXGIFactory1(&id, &factory), "graphics");
            for (uint c = 0; output == 0; c++)
            {
                nint found = 0;
                if (((delegate* unmanaged<nint, uint, nint*, int>)Call(factory, 12))(factory, c, &found) < 0) throw new IOException("the main screen was not found");
                for (uint o = 0; output == 0; o++)
                {
                    nint screen = 0;
                    if (((delegate* unmanaged<nint, uint, nint*, int>)Call(found, 7))(found, o, &screen) < 0) break;
                    OutputInfo info;
                    // The main screen is always at 0, 0.
                    if (((delegate* unmanaged<nint, OutputInfo*, int>)Call(screen, 7))(screen, &info) >= 0 && info.Attached != 0 && info is { Left: 0, Top: 0 }) (output, card) = (screen, found); else Free(screen);
                }
                if (output == 0) Free(found);
            }
            nint device = 0, context = 0;
            Check(D3D11CreateDevice(card, 0, 0, 0, null, 0, 7, &device, null, &context), "graphics card");
            (_device, _context) = (device, context);
            id = new("00cddea8-939b-4b83-a340-a685226666cc");
            Check(((delegate* unmanaged<nint, Guid*, nint*, int>)Call(output, 0))(output, &id, &one), "screen");
            nint copy = 0;
            Check(((delegate* unmanaged<nint, nint, nint*, int>)Call(one, 22))(one, device, &copy), "screen can't be read");
            _copy = copy;
            CopyInfo about;
            ((delegate* unmanaged<nint, CopyInfo*, void>)Call(copy, 7))(copy, &about);
            (_width, _height, _turned) = ((int)about.Width, (int)about.Height, (int)about.Turned);
            // Turned by 90 degrees, a column of the screen is a row in the picture.
            _rows = _turned is 2 or 4 ? Ambient.Columns : Ambient.Rows;
            var text = new TextureInfo { Width = about.Width, Height = (uint)_rows, Mips = 1, Layers = 1, Format = 87, Samples = 1, Usage = 3, Reads = 0x20000 };
            nint lines = 0;
            Check(((delegate* unmanaged<nint, TextureInfo*, nint, nint*, int>)Call(device, 5))(device, &text, 0, &lines), "memory");
            _lines = lines;
            Name = $"{_width} x {_height}, turned {_turned}";
        }
        catch { Dispose(); throw; }
        finally { Free(one); Free(output); Free(card); Free(factory); }
    }

    /// <summary>The colours now, or null when the picture is the same as last time.</summary>
    public double[]? Read()
    {
        // The last picture is only given back here. Until then Windows doesn't copy every frame for us.
        Release();
        FrameInfo info;
        nint resource = 0, picture = 0;
        var result = ((delegate* unmanaged<nint, uint, FrameInfo*, nint*, int>)Call(_copy, 8))(_copy, 30, &info, &resource);
        if ((uint)result == 0x887A0027) return null; // nothing new
        Check(result, "screen");
        _holds = true;
        try
        {
            var id = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
            Check(((delegate* unmanaged<nint, Guid*, nint*, int>)Call(resource, 0))(resource, &id, &picture), "picture");
            for (var i = 0; i < _rows; i++)
            {
                var y = (uint)((2 * i + 1) * _height / (2 * _rows));
                var box = new Box { Right = (uint)_width, Top = y, Bottom = y + 1, Back = 1 };
                ((delegate* unmanaged<nint, nint, uint, uint, uint, uint, nint, uint, Box*, void>)Call(_context, 46))(_context, _lines, 0, 0, (uint)i, 0, picture, 0, &box);
            }
            Mapped m;
            Check(((delegate* unmanaged<nint, nint, uint, uint, uint, Mapped*, int>)Call(_context, 14))(_context, _lines, 0, 1, 0, &m), "memory");
            try
            {
                var (data, line) = (m.Data, (long)m.Row);
                return Ambient.Colours((column, row) =>
                {
                    var (x, y) = Ambient.Place((column + 0.5) / Ambient.Columns, (row + 0.5) / Ambient.Rows, _turned);
                    var at = (byte*)data + Math.Min((int)(y * _rows), _rows - 1) * line + Math.Min((int)(x * _width), _width - 1) * 4;
                    return new(at[2], at[1], at[0]);
                });
            }
            finally { ((delegate* unmanaged<nint, nint, uint, void>)Call(_context, 15))(_context, _lines, 0); }
        }
        finally { Free(picture); Free(resource); }
    }

    private void Release()
    {
        if (!_holds) return;
        _holds = false;
        Check(((delegate* unmanaged<nint, int>)Call(_copy, 14))(_copy), "screen");
    }

    public void Dispose()
    {
        if (_holds) { _holds = false; _ = ((delegate* unmanaged<nint, int>)Call(_copy, 14))(_copy); }
        foreach (var x in new[] { _lines, _copy, _context, _device }) Free(x);
        _lines = _copy = _context = _device = 0;
    }

    private static void Check(int result, string what) { if (result < 0) throw new Win32Exception(result, $"{what} (0x{result:X8})"); }
    private static nint Call(nint thing, int place) => (*(nint**)thing)[place];
    private static void Free(nint thing) { if (thing != 0) Marshal.Release(thing); }

    [StructLayout(LayoutKind.Sequential)] private struct OutputInfo { public fixed char Name[32]; public int Left, Top, Right, Bottom, Attached, Turned; public nint Monitor; }
    [StructLayout(LayoutKind.Sequential)] private struct CopyInfo { public uint Width, Height, Rate, Per, Format, Order, Scaling, Turned; public int InMemory; }
    [StructLayout(LayoutKind.Sequential)] private struct FrameInfo { public long Shown, Mouse; public uint Frames; public int Joined, Protected, X, Y, Visible; public uint Details, Shape; }
    [StructLayout(LayoutKind.Sequential)] private struct TextureInfo { public uint Width, Height, Mips, Layers, Format, Samples, Quality, Usage, Binds, Reads, More; }
    [StructLayout(LayoutKind.Sequential)] private struct Box { public uint Left, Top, Front, Right, Bottom, Back; }
    [StructLayout(LayoutKind.Sequential)] private struct Mapped { public nint Data; public uint Row, Depth; }
    [DllImport("dxgi")] private static extern int CreateDXGIFactory1(Guid* id, nint* factory);
    [DllImport("d3d11")] private static extern int D3D11CreateDevice(nint card, int kind, nint software, uint flags, uint* levels, uint count, uint version, nint* device, uint* level, nint* context);
}
