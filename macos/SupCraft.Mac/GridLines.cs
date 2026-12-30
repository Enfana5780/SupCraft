using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace SupCraft.Mac;

// Queue guides use the same columns and row height as the task table.
internal sealed class GridLines : Control
{
    readonly bool table;
    int dataRows;
    public int DataRows { get => dataRows; set { if (dataRows == value) return; dataRows = value; InvalidateVisual(); } }
    public static readonly StyledProperty<IBrush?> LineBrushProperty = AvaloniaProperty.Register<GridLines, IBrush?>(nameof(LineBrush));
    public IBrush? LineBrush { get => GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }
    static GridLines() => AffectsRender<GridLines>(LineBrushProperty);
    public GridLines(bool table) { this.table = table; Appearance.Bind(this, LineBrushProperty, "Line"); }
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        double width = Bounds.Width, height = Bounds.Height;
        var pen = new Pen(LineBrush, 1);
        double top = table ? 26 : 0;
        if (table) context.DrawLine(pen, new Point(0, top - 0.5), new Point(width, top - 0.5));
        for (double y = top + (table ? dataRows + 1 : 1) * 36; y < height; y += 36) context.DrawLine(pen, new Point(0, y - 0.5), new Point(width, y - 0.5));
        foreach (double x in new[] { 70d, 70 + Math.Max(0, width - 70) * 1.5 / 2.5 })
            context.DrawLine(pen, new Point(x - 0.5, 0), new Point(x - 0.5, height));
    }
}
