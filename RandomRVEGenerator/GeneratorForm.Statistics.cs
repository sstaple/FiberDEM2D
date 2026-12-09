#nullable enable

using System;
using System.Drawing;
using System.Windows.Forms;

namespace RandomRVEGenerator;

internal sealed partial class GeneratorForm
{
    private GroupBox CreateStatisticsGroup()
    {
        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, RowCount = values.Length,
            Padding = new Padding(2, 0, 2, 1)
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        AddMetric(0, new StatisticSymbol("V", "f, target"), "Requested fiber volume fraction",
            "Target fraction of the cell occupied by fibers.");
        AddMetric(1, new StatisticSymbol("V", "f"), "Achieved fiber volume fraction (nominal)",
            "Sum of the primary fiber areas divided by the cell area. An overlap contributes to each fiber's area.");
        AddMetric(2, new StatisticSymbol("N", "f"), "Fiber count",
            "Number of primary fibers in the packing. Periodic images are excluded.");
        AddMetric(3, new StatisticSymbol("Y × Z"), "Cell width × height",
            "Extent of the packing cell along Y and Z, in the length units used by the inputs.");
        AddMetric(4, new StatisticSymbol("V", "f mdn", "j"), "Median local fiber volume fraction",
            "50th percentile of the local fiber fractions measured on the retained Delaunay triangles.");
        AddMetric(5, new StatisticSymbol("V", "f iqr", "j"), "Interquartile range of local fiber volume fraction",
            "75th percentile minus 25th percentile of the local fiber fractions measured on the retained Delaunay triangles.");
        AddMetric(6, new StatisticSymbol("A", "ρ", suffix: " (FC)"), "Fiber-cluster area density",
            "Fraction of the analyzed triangle area occupied by fiber clusters, which have high local fiber volume fractions.");
        AddMetric(7, new StatisticSymbol("A", "ρ", suffix: " (MRC)"), "Matrix-rich-cluster area density",
            "Fraction of the analyzed triangle area occupied by matrix-rich clusters, which have low local fiber volume fractions.");
        AddMetric(8, new StatisticSymbol("N", "k", overbar: true, suffix: " (FC)"), "Normalized number of fiber clusters",
            "Number of fiber clusters per primary fiber.");
        AddMetric(9, new StatisticSymbol("N", "k", overbar: true, suffix: " (MRC)"), "Normalized number of matrix-rich clusters",
            "Number of matrix-rich clusters per primary fiber.");

        var group = Group("Statistics", table);
        group.AutoSize = true;
        group.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        tips.SetToolTip(group, "Hover over or click an information button for the metric's definition. Local and cluster descriptors use the same edge treatment for both wall modes.");
        return group;

        void AddMetric(int row, StatisticSymbol symbol, string name, string definition)
        {
            var value = new Label
            {
                Text = "—", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(4, 0, 0, 0)
            };
            Button info = CreateInfoButton(name, definition, width: 24);
            symbol.AccessibleName = value.AccessibleName = name;
            SetHelp(symbol, name, definition);
            SetHelp(value, name, definition);

            var nameAndInfo = new FlowLayoutPanel
            {
                AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Left, Margin = Padding.Empty,
                TabIndex = row
            };
            nameAndInfo.Controls.Add(symbol);
            nameAndInfo.Controls.Add(info);
            values[row] = value;
            table.Controls.Add(nameAndInfo, 0, row);
            table.Controls.Add(value, 1, row);
        }
    }
}

/// <summary>Draws small subscripts, superscripts, and the overbar used in the packing statistics.</summary>
internal sealed class StatisticSymbol : Control
{
    private const TextFormatFlags GlyphFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
    private readonly string symbol;
    private readonly string subscript;
    private readonly string superscript;
    private readonly bool overbar;
    private readonly string suffix;

    public StatisticSymbol(string symbol, string subscript = "", string superscript = "", bool overbar = false,
        string suffix = "")
    {
        this.symbol = symbol;
        this.subscript = subscript;
        this.superscript = superscript;
        this.overbar = overbar;
        this.suffix = suffix;
        AutoSize = true;
        Anchor = AnchorStyles.Left;
        Margin = new Padding(2, 0, 2, 0);
        TabStop = false;
        AccessibleRole = AccessibleRole.StaticText;
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        using var scriptFont = MakeScriptFont();
        int width = Measure(symbol, Font) + ScriptWidth(scriptFont) + Measure(suffix, Font);
        int height = Font.Height + LogicalToDeviceUnits(5);
        return new Size(width + LogicalToDeviceUnits(2), height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var scriptFont = MakeScriptFont();
        int mainWidth = Measure(symbol, Font);
        int y = LogicalToDeviceUnits(2);
        TextRenderer.DrawText(e.Graphics, symbol, Font, new Point(0, y), ForeColor, GlyphFlags);
        if (subscript.Length != 0)
            TextRenderer.DrawText(e.Graphics, subscript, scriptFont, new Point(mainWidth, y + Font.Height - scriptFont.Height + 2),
                ForeColor, GlyphFlags);
        if (superscript.Length != 0)
            TextRenderer.DrawText(e.Graphics, superscript, scriptFont, new Point(mainWidth, 0), ForeColor, GlyphFlags);

        if (suffix.Length != 0)
            TextRenderer.DrawText(e.Graphics, suffix, Font, new Point(mainWidth + ScriptWidth(scriptFont), y),
                ForeColor, GlyphFlags);

        if (overbar)
        {
            using var rule = new Pen(ForeColor);
            e.Graphics.DrawLine(rule, 0, y, mainWidth - 1, y);
        }
    }

    private int ScriptWidth(Font font) => Math.Max(Measure(subscript, font), Measure(superscript, font));

    private Font MakeScriptFont() => new(Font.FontFamily, Font.Size * 0.72f, Font.Style, Font.Unit);

    private static int Measure(string text, Font font) =>
        text.Length == 0 ? 0 : TextRenderer.MeasureText(text, font, Size.Empty, GlyphFlags).Width;
}
