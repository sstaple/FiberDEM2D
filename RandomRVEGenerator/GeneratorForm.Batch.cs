#nullable enable

using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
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

    private readonly TableLayoutPanel batchFields;

    private TableLayoutPanel CreateBatchFields()
    {
        var fields = SettingsFields();
        fields.ColumnStyles[0].Width = 55;
        fields.ColumnStyles[1].Width = 45;
        AddFullWidth(fields, LabelFor("Generate new packings using the current settings."));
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
        return fields;

        void UpdateMeshVisibility()
        {
            SetInputVisibility(familyLabel, meshFamily, generateMesh.Checked);
            crossPlyOption.Visible = generateMesh.Checked;
            SetInputVisibility(thicknessLabel, crossPlyThickness, generateMesh.Checked && useCrossPly.Checked);
            if (crossPlyThickness.Visible && fields.Parent is ScrollableControl container)
                container.ScrollControlIntoView(crossPlyThickness);
        }
    }

    private DialogResult ShowBatchOptions()
    {
        var checkboxes = new[] { generateMesh, useCrossPly, saveResults, saveVfStatistics, saveConnectionPlot };
        bool[] checkedBefore = checkboxes.Select(option => option.Checked).ToArray();
        decimal priorRepetitions = repetitions.Value;
        decimal priorThickness = crossPlyThickness.Value;
        int priorPackingMode = packingMode.SelectedIndex;
        int priorFamily = meshFamily.SelectedIndex;

        using var dialog = new Form
        {
            Text = "Run as Batch",
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            AutoScaleMode = AutoScaleMode.Dpi,
            ClientSize = new Size(440, 390),
            Padding = new Padding(8)
        };

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var settings = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        settings.Controls.Add(batchFields);
        layout.Controls.Add(settings, 0, 0);

        var run = new Button { Text = "&Run Batch…", DialogResult = DialogResult.Yes, AutoSize = true };
        var apply = new Button { Text = "&Apply Settings", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true, CausesValidation = false };
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.RightToLeft
        };
        actions.Controls.AddRange([cancel, run, apply]);
        layout.Controls.Add(actions, 0, 1);
        dialog.Controls.Add(layout);
        dialog.AcceptButton = apply;
        dialog.CancelButton = cancel;

        DialogResult result;
        try
        {
            result = dialog.ShowDialog(this);
        }
        finally
        {
            settings.Controls.Remove(batchFields);
        }

        if (result == DialogResult.Cancel)
        {
            repetitions.Value = priorRepetitions;
            crossPlyThickness.Value = priorThickness;
            packingMode.SelectedIndex = priorPackingMode;
            meshFamily.SelectedIndex = priorFamily;
            for (int i = 0; i < checkboxes.Length; i++)
                checkboxes[i].Checked = checkedBefore[i];
        }

        return result;
    }

    private async Task ChooseBatchDestinationAsync()
    {
        if (ShowBatchOptions() != DialogResult.Yes)
            return;

        using var folder = new FolderBrowserDialog
        {
            Description = "Choose where to create the batch output folder",
            UseDescriptionForTitle = true,
            SelectedPath = workingFolder
        };
        if (folder.ShowDialog(this) == DialogResult.OK)
            await RunBatchAsync(folder.SelectedPath);
    }

    private async Task RunBatchAsync(string parentFolder)
    {
        bool canRelax = relax.Enabled;
        string? batchFolder = null;
        try
        {
            RandomRVEGenerationOptions options = ReadOptions();
            options.NRepetitions = (int)repetitions.Value;
            RandomRVEFileOptions fileOptions = ReadBatchOptions();
            if (fileOptions.MeshFamily != null && fileOptions.CrossPlyThickness != null && !options.SolidBoundaryZ)
                throw new InvalidOperationException("Cross-ply layers require a solid Z boundary.");

            RandomRVEInputDocument document = inputDocument ?? RandomRVEInputDocument.Create();
            string name = inputName ?? "RandomRVEInput.txt";
            string batchId = Guid.NewGuid().ToString("N")[..8];
            string folderName = $"Batch_{DateTime.Now:yyyy-MM-dd_HHmmss}_{batchId}";
            batchFolder = Path.Combine(parentFolder, folderName);

            SetBusy(true);
            relax.Enabled = false;
            SetStatus($"Running batch of {options.NRepetitions:N0} packings…");
            await Task.Run(() =>
            {
                Directory.CreateDirectory(batchFolder);
                document.Save(Path.Combine(batchFolder, name), options, fileOptions);
                new RandomRVEGeneratorInputFile(name, batchFolder).Initiate();
            });
            SetStatus($"Batch finished. Files saved to {batchFolder}");
        }
        catch (Exception ex)
        {
            string location = Directory.Exists(batchFolder) ? $" Files written so far are in {batchFolder}." : "";
            SetStatus($"Batch failed.{location}");
            MessageBox.Show(this, ex.Message + location, "Run as Batch", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            SetBusy(false);
            relax.Enabled = canRelax;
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
