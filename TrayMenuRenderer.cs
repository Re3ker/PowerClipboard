using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PowerClipboard;

internal sealed class TrayContextMenu : ContextMenuStrip
{
    private int measuredDpi;

    internal TrayContextMenu()
    {
        BackColor = TrayMenuRenderer.SurfaceColor;
        ForeColor = TrayMenuRenderer.TextColor;
        Renderer = new TrayMenuRenderer();
        ShowImageMargin = false;
        ShowCheckMargin = false;
        AutoSize = false;
    }

    protected override Padding DefaultPadding => new(LogicalToDeviceUnits(8));

    protected override void OnOpening(CancelEventArgs e)
    {
        ApplyItemSizes();
        base.OnOpening(e);
    }

    protected override void OnOpened(EventArgs e)
    {
        if (measuredDpi != DeviceDpi)
            ApplyItemSizes();
        base.OnOpened(e);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (ClientSize.Width < 2 || ClientSize.Height < 2)
            return;
        using var outline = TrayMenuRenderer.RoundedRectangle(ClientRectangle, LogicalToDeviceUnits(12));
        Region = new Region(outline);
    }

    private void ApplyItemSizes()
    {
        const TextFormatFlags textFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
        var textSizes = Items.OfType<ToolStripMenuItem>()
            .Select(item => TextRenderer.MeasureText(item.Text, item.Font, Size.Empty, textFlags)).DefaultIfEmpty().ToArray();
        int width = Math.Max(LogicalToDeviceUnits(152), textSizes.Max(size => size.Width) + LogicalToDeviceUnits(24));
        int height = Math.Max(LogicalToDeviceUnits(32), textSizes.Max(size => size.Height) + LogicalToDeviceUnits(10));
        int inset = LogicalToDeviceUnits(8);
        int totalHeight = Padding.Vertical;
        measuredDpi = DeviceDpi;

        SuspendLayout();
        try
        {
            foreach (ToolStripItem item in Items)
            {
                item.AutoSize = false;
                item.Margin = new Padding(inset, 0, inset, 0);
                int itemHeight = item is ToolStripSeparator ? LogicalToDeviceUnits(9) : height;
                item.Size = new Size(width, itemHeight);
                totalHeight += itemHeight;
            }
            Size = new Size(width + inset * 2, totalHeight);
        }
        finally { ResumeLayout(performLayout: true); }
    }
}

internal sealed class TrayMenuRenderer : ToolStripRenderer
{
    internal static readonly Color SurfaceColor = Color.FromArgb(31, 27, 39);
    internal static readonly Color TextColor = Color.FromArgb(244, 239, 250);
    private static readonly Color MenuBorder = Color.FromArgb(68, 55, 82);
    private static readonly Color SelectedBorder = Color.FromArgb(133, 102, 172);

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        var bounds = e.ToolStrip.ClientRectangle;
        if (bounds.Width == 0 || bounds.Height == 0)
            return;
        using var background = new LinearGradientBrush(bounds, Color.FromArgb(38, 32, 49), SurfaceColor, 90f);
        e.Graphics.FillRectangle(background, bounds);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        var bounds = e.ToolStrip.ClientRectangle;
        if (bounds.Width < 2 || bounds.Height < 2)
            return;
        using var shape = RoundedRectangle(new RectangleF(.5f, .5f, bounds.Width - 1, bounds.Height - 1),
            e.ToolStrip.LogicalToDeviceUnits(12));
        DrawShape(e.Graphics, shape, MenuBorder);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected && !e.Item.Pressed)
            return;

        int inset = e.ToolStrip?.LogicalToDeviceUnits(2) ?? 2;
        var bounds = new RectangleF(.5f, inset + .5f, e.Item.Width - 1, e.Item.Height - 2 * inset - 1);
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return;
        using var shape = RoundedRectangle(bounds, e.ToolStrip?.LogicalToDeviceUnits(7) ?? 7);
        using var fill = new LinearGradientBrush(bounds, Color.FromArgb(73, 54, 97), Color.FromArgb(57, 44, 77), 90f);
        DrawShape(e.Graphics, shape, SelectedBorder, fill);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        int inset = e.ToolStrip?.LogicalToDeviceUnits(12) ?? 12;
        var bounds = new Rectangle(inset, 0, Math.Max(0, e.Item.Width - 2 * inset), e.Item.Height);
        TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, bounds,
            e.Item.Enabled ? TextColor : Color.FromArgb(152, 145, 166),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
            TextFormatFlags.NoPadding | TextFormatFlags.HidePrefix);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        int inset = Math.Max(0, (e.ToolStrip?.LogicalToDeviceUnits(20) ?? 20) - e.Item.Bounds.Left);
        int center = e.Item.Height / 2;
        using var line = new Pen(MenuBorder);
        e.Graphics.DrawLine(line, inset, center, e.Item.Width - inset - 1, center);
    }

    private static void DrawShape(Graphics graphics, GraphicsPath shape, Color border, Brush? fill = null)
    {
        var state = graphics.Save();
        try
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            if (fill is not null)
                graphics.FillPath(fill, shape);
            using var pen = new Pen(border);
            graphics.DrawPath(pen, shape);
        }
        finally { graphics.Restore(state); }
    }

    internal static GraphicsPath RoundedRectangle(RectangleF bounds, int radius)
    {
        float diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        var path = new GraphicsPath();
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}
