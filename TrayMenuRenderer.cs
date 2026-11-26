using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PowerClipboard;

internal sealed class TrayMenuRenderer : ToolStripProfessionalRenderer
{
    internal static readonly Color SurfaceColor = Color.FromArgb(31, 27, 39);
    internal static readonly Color TextColor = Color.FromArgb(244, 239, 250);
    private static readonly Color SelectedColor = Color.FromArgb(65, 49, 87);
    private static readonly Color SelectedBorder = Color.FromArgb(136, 103, 178);

    internal TrayMenuRenderer() : base(new TrayColors { UseSystemColors = false }) => RoundedEdges = false;

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected && !e.Item.Pressed)
            return;

        var bounds = Rectangle.Inflate(new Rectangle(Point.Empty, e.Item.Size), -2, -1);
        int diameter = Math.Min(10, Math.Min(bounds.Width, bounds.Height) - 1);
        if (diameter <= 0)
            return;

        using var shape = new GraphicsPath();
        shape.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        shape.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        shape.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        shape.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        shape.CloseFigure();

        using var fill = new SolidBrush(SelectedColor);
        using var border = new Pen(SelectedBorder);
        var state = e.Graphics.Save();
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.FillPath(fill, shape);
        e.Graphics.DrawPath(border, shape);
        e.Graphics.Restore(state);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? TextColor : Color.FromArgb(152, 145, 166);
        base.OnRenderItemText(e);
    }

    private sealed class TrayColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => SurfaceColor;
        public override Color MenuBorder => Color.FromArgb(58, 48, 73);
        public override Color SeparatorDark => MenuBorder;
        public override Color SeparatorLight => SurfaceColor;
    }
}
