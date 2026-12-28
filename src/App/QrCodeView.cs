using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AtlasControl;

/// <summary>Draws the block-character QR code printed by DepotDownloader as a crisp square.</summary>
internal sealed class QrCodeView : Control
{
    private string[] _rows = [];

    public void SetRows(string[] rows)
    {
        if (rows.SequenceEqual(_rows)) return;
        _rows = rows;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        if (_rows.Length == 0 || Bounds.Width <= 0 || Bounds.Height <= 0) return;
        var cols = _rows.Max(r => r.Length) / 2;
        if (cols <= 0) return;
        var size = Math.Min(Bounds.Width / cols, Bounds.Height / _rows.Length);
        var left = (Bounds.Width - size * cols) / 2;
        var top = (Bounds.Height - size * _rows.Length) / 2;
        context.DrawRectangle(Brushes.White, null, new Rect(0, 0, Bounds.Width, Bounds.Height));
        for (var r = 0; r < _rows.Length; r++)
            for (var c = 0; c < cols; c++)
                if (c * 2 < _rows[r].Length && _rows[r][c * 2] != ' ')
                    context.DrawRectangle(Brushes.Black, null, new Rect(left + c * size, top + r * size, size + 0.5, size + 0.5));
    }
}
