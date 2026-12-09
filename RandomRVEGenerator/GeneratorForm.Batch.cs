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
    private readonly ComboBox packingMode = Choice("Off", "With projections", "Primary only");
    private readonly CheckBox saveResults = new() { Text = "Record relaxation history", AutoSize = true };
    private readonly CheckBox saveVfStatistics = new() { Text = "Save legacy local Vf statistics", AutoSize = true };
    private readonly CheckBox saveConnectionPlot = new() { Text = "Save connection plot", AutoSize = true };
    private readonly CheckBox generateMesh = new() { Text = "Generate FxT Mesh", AutoSize = true };
    private readonly ComboBox meshFamily = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly CheckBox useCrossPly = new() { Text = "Add cross-ply layers", AutoSize = true };
    private readonly NumericUpDown crossPlyThickness = Number(1m, 0.00000001m, decimal.MaxValue, 5, 0.05m);

    private TabPage CreateBatchTab()
    {
        var fields = SettingsFields();
        fields.ColumnStyles[0].Width = 55;
        fields.ColumnStyles[1].Width = 45;
        AddFullWidth(fields, LabelFor("Used by input-file batch runs."));
        AddInput(fields, "Repetitions", repetitions, InputHelp.Repetitions);
        packingMode.SelectedIndex = 1;
        AddInput(fields, "Packing CSV", packingMode, InputHelp.PackingCsv);
        packingMode.Margin = new Padding(0, 2, 3, 2);
        AddCheckbox(fields, generateMesh, InputHelp.GenerateMesh);
        foreach (FxTElementFamily family in Enum.GetValues<FxTElementFamily>())
        {
            int code = (int)family;
            string text = code >= 20 ? $"Type {code - 20} (2.5D)" : $"Type {code}";
            meshFamily.Items.Add(new MeshChoice(family, text));
        }
        meshFamily.SelectedIndex = 0;
        Label familyLabel = AddInput(fields, "Element family", meshFamily, InputHelp.MeshFamily,
            indent: 1, helpName: "FxT element family");
        Control crossPlyOption = AddCheckbox(fields, useCrossPly, InputHelp.CrossPly, indent: 1);
        Label thicknessLabel = AddInput(fields, "Layer thickness", crossPlyThickness, InputHelp.CrossPlyThickness,
            indent: 2, helpName: "Cross-ply thickness");
        AddCheckbox(fields, saveResults, InputHelp.RecordHistory);
        AddCheckbox(fields, saveVfStatistics, InputHelp.LegacyStatistics);
        AddCheckbox(fields, saveConnectionPlot, InputHelp.ConnectionPlot, indent: 1);

        saveVfStatistics.CheckedChanged += (_, _) => saveConnectionPlot.Enabled = saveVfStatistics.Checked;
        saveConnectionPlot.Enabled = saveVfStatistics.Checked;
        generateMesh.CheckedChanged += (_, _) => UpdateMeshVisibility();
        useCrossPly.CheckedChanged += (_, _) => UpdateMeshVisibility();
        UpdateMeshVisibility();
        return SettingsTab("Batch && Output", fields);

        void UpdateMeshVisibility()
        {
            SetInputVisibility(familyLabel, meshFamily, generateMesh.Checked);
            crossPlyOption.Visible = generateMesh.Checked;
            SetInputVisibility(thicknessLabel, crossPlyThickness, generateMesh.Checked && useCrossPly.Checked);
            if (crossPlyThickness.Visible && fields.Parent is TabPage batchTab)
                batchTab.ScrollControlIntoView(crossPlyThickness);
        }
    }

    private void LoadBatchOptions(RandomRVEFileOptions options)
    {
        packingMode.SelectedIndex = PackingModeOf(options);
        saveResults.Checked = options.SaveResults;
        saveVfStatistics.Checked = options.SaveVfStatistics;
        saveConnectionPlot.Checked = options.SaveConnectionPlot;

        meshFamily.SelectedIndex = 0;
        if (options.MeshFamily is { } imported)
        {
            MeshChoice? choice = meshFamily.Items.OfType<MeshChoice>().FirstOrDefault(item => item.Family == imported);
            if (choice == null)
            {
                choice = new MeshChoice(imported, $"Type {(int)imported} (from file)");
                meshFamily.Items.Add(choice);
            }
            meshFamily.SelectedItem = choice;
        }
        useCrossPly.Checked = options.CrossPlyThickness.HasValue;
        generateMesh.Checked = options.MeshFamily.HasValue;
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
        // Preserve a dormant CrossPly setting in an imported file that had no FxTMesh directive.
        if (generateMesh.Checked || options.MeshFamily.HasValue)
        {
            options.CrossPlyThickness = generateMesh.Checked && useCrossPly.Checked ?
                ReadNumber(crossPlyThickness, options.CrossPlyThickness ?? 1.0) : null;
        }
        options.MeshFamily = generateMesh.Checked ? (meshFamily.SelectedItem as MeshChoice)?.Family : null;
        return options;
    }

    private static int PackingModeOf(RandomRVEFileOptions options) =>
        options.SaveFinalPositions ? 1 : options.SaveFinalPositionsWithoutProjections ? 2 : 0;

    private sealed record MeshChoice(FxTElementFamily Family, string Text)
    {
        public override string ToString() => Text;
    }
}
