#nullable enable

using System;
using System.Linq;
using System.Windows.Forms;
using FDEMCore;
using FDEMCore.FxTMesh.Meshing;

namespace RandomRVEGenerator;

internal sealed partial class GeneratorForm
{
    private readonly NumericUpDown repetitions = Number(1m, 1m, int.MaxValue, 0, 1m);
    private readonly ComboBox packingMode = Choice("Off", "With projections", "Primary fibers only");
    private readonly CheckBox saveResults = new() { Text = "Record relaxation history", AutoSize = true };
    private readonly CheckBox saveVfStatistics = new() { Text = "Save legacy local Vf statistics", AutoSize = true };
    private readonly CheckBox saveConnectionPlot = new() { Text = "Save connection plot", AutoSize = true };
    private readonly ComboBox meshFamily = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly CheckBox useCrossPly = new() { Text = "Add cross-ply layers", AutoSize = true };
    private readonly NumericUpDown crossPlyThickness = Number(1m, 0.00000001m, decimal.MaxValue, 5, 0.05m);

    private TabPage CreateBatchTab()
    {
        var fields = SettingsFields();
        fields.ColumnStyles[0].Width = 50;
        fields.ColumnStyles[1].Width = 50;
        AddFullWidth(fields, LabelFor("Used by input-file batch runs."));
        AddInput(fields, "Repetitions", repetitions);
        packingMode.SelectedIndex = 1;
        AddInput(fields, "Packing CSV", packingMode);
        AddFullWidth(fields, saveResults);
        AddFullWidth(fields, saveVfStatistics);
        saveConnectionPlot.Margin = new Padding(20, 3, 3, 3);
        AddFullWidth(fields, saveConnectionPlot);

        meshFamily.Items.Add(new MeshChoice(null, "Off"));
        foreach (FxTElementFamily family in Enum.GetValues<FxTElementFamily>())
        {
            int code = (int)family;
            string text = code >= 20 ? $"Type {code - 20} (2.5D)" : $"Type {code}";
            meshFamily.Items.Add(new MeshChoice(family, text));
        }
        meshFamily.SelectedIndex = 0;
        AddInput(fields, "FxT element family", meshFamily);
        AddFullWidth(fields, useCrossPly);
        AddInput(fields, "Cross-ply thickness", crossPlyThickness);

        tips.SetToolTip(saveResults, "SaveResults. Writes playback history for PlotFDEM.");
        tips.SetToolTip(saveVfStatistics, "SaveVfStatistics. Writes statistics to the packing CSV.");
        tips.SetToolTip(saveConnectionPlot, "SaveConnectionPlot. Applies when legacy local Vf statistics are saved.");
        tips.SetToolTip(useCrossPly, "CrossPly. Applies when an FxT element family is selected.");

        saveVfStatistics.CheckedChanged += (_, _) => RefreshBatchControls();
        meshFamily.SelectedIndexChanged += (_, _) => RefreshBatchControls();
        useCrossPly.CheckedChanged += (_, _) => RefreshBatchControls();
        RefreshBatchControls();
        return SettingsTab("Batch && Output", fields);
    }

    private void RefreshBatchControls()
    {
        saveConnectionPlot.Enabled = saveVfStatistics.Checked;
        useCrossPly.Enabled = meshFamily.SelectedIndex > 0;
        crossPlyThickness.Enabled = meshFamily.SelectedIndex > 0 && useCrossPly.Checked;
    }

    private void LoadBatchOptions(RandomRVEFileOptions options)
    {
        packingMode.SelectedIndex = PackingModeOf(options);
        saveResults.Checked = options.SaveResults;
        saveVfStatistics.Checked = options.SaveVfStatistics;
        saveConnectionPlot.Checked = options.SaveConnectionPlot;

        MeshChoice? choice = meshFamily.Items.OfType<MeshChoice>().FirstOrDefault(item => item.Family == options.MeshFamily);
        if (choice == null && options.MeshFamily is { } imported)
        {
            choice = new MeshChoice(imported, $"Type {(int)imported} (from file)");
            meshFamily.Items.Add(choice);
        }
        meshFamily.SelectedItem = choice;
        useCrossPly.Checked = options.CrossPlyThickness.HasValue;
        RefreshBatchControls();
    }

    private RandomRVEFileOptions ReadBatchOptions()
    {
        var options = inputDocument?.CreateFileOptions() ?? new RandomRVEFileOptions { SaveFinalPositions = true };
        int mode = packingMode.SelectedIndex;
        if (mode != PackingModeOf(options))
        {
            options.SaveFinalPositions = mode == 1;
            options.SaveFinalPositionsWithoutProjections = mode == 2;
        }

        options.SaveResults = saveResults.Checked;
        options.SaveVfStatistics = saveVfStatistics.Checked;
        options.SaveConnectionPlot = saveConnectionPlot.Checked;
        options.MeshFamily = (meshFamily.SelectedItem as MeshChoice)?.Family;
        options.CrossPlyThickness = useCrossPly.Checked ?
            ReadNumber(crossPlyThickness, options.CrossPlyThickness ?? 1.0) : null;
        return options;
    }

    private static int PackingModeOf(RandomRVEFileOptions options) =>
        options.SaveFinalPositions ? 1 : options.SaveFinalPositionsWithoutProjections ? 2 : 0;

    private sealed record MeshChoice(FxTElementFamily? Family, string Text)
    {
        public override string ToString() => Text;
    }
}
