#nullable enable

using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using FDEMCore;
using FDEMCore.FxTMesh.IO;
using FDEMCore.FxTMesh.Meshing;
using FxTMeshGenerator.IO;

namespace RandomRVEGenerator;

internal sealed partial class GeneratorForm
{
    private readonly ToolStripMenuItem exportMenu = new("&Export") { Enabled = false };
    private readonly ToolStripMenuItem exportPackFile = new("&Pack File…") { Enabled = false };
    private readonly ToolStripMenuItem exportStatistics = new("&Statistics…") { Enabled = false };
    private readonly ToolStripMenuItem exportRelaxationHistory = new("&Relaxation History…") { Enabled = false };

    private void AddExportItems()
    {
        exportPackFile.Click += (_, _) => SavePacking();
        exportStatistics.Click += async (_, _) => await ExportRunCsvAsync(
            "Statistics", "statistics", (run, path) => run.SaveStatistics(path));
        exportRelaxationHistory.Click += async (_, _) => await ExportRunCsvAsync(
            "Relaxation History", "relaxation_history", (run, path) => run.SaveRelaxationHistory(path));
        exportMenu.DropDownItems.AddRange([exportPackFile,
            new ToolStripMenuItem("&FxT Mesh…", null, async (_, _) => await ExportFxTMeshAsync()),
            exportStatistics, exportRelaxationHistory]);
    }

    private async Task ExportRunCsvAsync(string title, string suffix, Action<PackingRun, string> saveCsv)
    {
        if (latestRun is not { Packing: not null } run)
            return;

        using var dialog = UseWorkingFolder(new SaveFileDialog
        {
            Title = $"Export {title}", Filter = "CSV files (*.csv)|*.csv", DefaultExt = "csv",
            AddExtension = true, FileName = $"packing_{run.Id:N}_{suffix}.csv"
        });
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        string destination = dialog.FileName;
        SetBusy(true);
        try
        {
            await Task.Run(() => saveCsv(run, destination));
            SetStatus($"{title} saved to {destination}");
        }
        catch (Exception ex)
        {
            SetStatus($"{title} could not be saved. {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task ExportFxTMeshAsync()
    {
        RandomPack? packing = latestRun?.Packing ?? pendingSeed?.Packing;
        if (packing == null || ChooseFxTExportOptions(packing) is not { } options)
            return;

        using var folder = new FolderBrowserDialog
        {
            Description = "Choose where to create the FxT mesh folder",
            UseDescriptionForTitle = true,
            SelectedPath = workingFolder
        };
        if (folder.ShowDialog(this) != DialogResult.OK)
            return;

        string parentFolder = folder.SelectedPath;
        bool canRelax = relax.Enabled;
        SetBusy(true);
        relax.Enabled = false;
        SetStatus("Exporting FxT mesh…");
        try
        {
            string path = await Task.Run(() => WriteFxTDeck(packing, parentFolder, options.Family, options.Thickness,
                options.IncludeParaView));
            SetStatus($"FxT mesh saved to {path}");
        }
        catch (Exception ex)
        {
            SetStatus($"FxT mesh could not be saved. {ex.Message}");
            MessageBox.Show(this, ex.Message, "FxT Mesh Export", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            SetBusy(false);
            relax.Enabled = canRelax;
        }
    }

    private (FxTElementFamily Family, double? Thickness, bool IncludeParaView)? ChooseFxTExportOptions(RandomPack packing)
    {
        using var dialog = new Form
        {
            Text = "Export FxT Mesh",
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            AutoScaleMode = AutoScaleMode.Dpi,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(380, 0),
            Padding = new Padding(8)
        };

        var fields = SettingsFields();
        fields.Dock = DockStyle.Fill;
        var family = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        foreach (MeshChoice elementFamily in meshFamily.Items)
            family.Items.Add(elementFamily);
        family.SelectedIndex = meshFamily.SelectedIndex;
        AddInput(fields, "Element family", family, InputHelp.MeshFamily);

        var diagram = new FxTElementFamilyDiagram();
        AddFullWidth(fields, diagram);
        family.SelectedIndexChanged += (_, _) => diagram.ShowFamily((family.SelectedItem as MeshChoice)?.Family);
        diagram.ShowFamily((family.SelectedItem as MeshChoice)?.Family);

        bool solidZ = packing.Boundary.Walls[4].BoundaryType == BoundaryType.Solid;
        using var addCrossPly = new CheckBox { Text = "Add cross-ply layers", AutoSize = true, Checked = useCrossPly.Checked };
        using var thickness = Number(Math.Max(crossPlyThickness.Value, 0.00000001m), 0.00000001m, decimal.MaxValue,
            Math.Max(crossPlyThickness.DecimalPlaces, 8), 0.05m);
        if (solidZ)
        {
            AddCheckbox(fields, addCrossPly, InputHelp.CrossPly);
            Label thicknessLabel = AddInput(fields, "Layer thickness", thickness, InputHelp.CrossPlyThickness, indent: 1);
            addCrossPly.CheckedChanged += (_, _) => SetInputVisibility(thicknessLabel, thickness, addCrossPly.Checked);
            SetInputVisibility(thicknessLabel, thickness, addCrossPly.Checked);
        }
        else
        {
            AddFullWidth(fields, LabelFor("Cross-ply layers require a solid Z boundary."));
        }

        var includeParaView = new CheckBox { Text = "Include ParaView file (.vtk)", AutoSize = true };
        AddCheckbox(fields, includeParaView, InputHelp.ParaViewExport);

        var next = new Button { Text = "&Choose Folder…", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.RightToLeft,
            Margin = new Padding(0, 12, 0, 0)
        };
        buttons.Controls.AddRange([cancel, next]);
        AddFullWidth(fields, buttons);
        dialog.Controls.Add(fields);
        dialog.AcceptButton = next;
        dialog.CancelButton = cancel;

        if (dialog.ShowDialog(this) != DialogResult.OK || family.SelectedItem is not MeshChoice choice)
            return null;

        return (choice.Family, solidZ && addCrossPly.Checked ? (double)thickness.Value : null, includeParaView.Checked);
    }

    private static string WriteFxTDeck(RandomPack packing, string parentFolder, FxTElementFamily family,
        double? thickness, bool includeParaView)
    {
        FEMesh mesh = FDEMCore.FxTMesh.FxTMeshGenerator.GenerateFromPack(packing, elementConfig: family);
        CellBoundary boundary = packing.Boundary;
        if (thickness is double layerThickness)
        {
            // Cross-ply meshing expands the boundary dimensions used in the deck.
            boundary = new CellBoundary((double[])boundary.ODimensions.Clone(), boundaryTypes: packing.BoundaryTypes);
            mesh = CrossPlyMeshAugmenter.AddZCrossPly(mesh, boundary, layerThickness, family);
        }

        string stagingFolder = Path.Combine(parentFolder, $".fxt-{Guid.NewGuid():N}");
        try
        {
            FxTInputDeckWriter.WriteMeshDeck(stagingFolder, mesh, boundary);
            if (includeParaView)
                VtkLegacyWriter.WriteUnstructuredMesh(Path.Combine(stagingFolder, "mesh"), mesh);

            for (int copy = 1; ; copy++)
            {
                string folderName = copy == 1 ? "Packing_FxT" : $"Packing_{copy}_FxT";
                string destination = Path.Combine(parentFolder, folderName);
                try
                {
                    Directory.Move(stagingFolder, destination);
                    return destination;
                }
                catch (IOException) when (Path.Exists(destination))
                {
                    // Another deck already has this name.
                }
            }
        }
        finally
        {
            if (Directory.Exists(stagingFolder))
            {
                foreach (string path in Directory.EnumerateFiles(stagingFolder))
                    File.Delete(path);
                Directory.Delete(stagingFolder);
            }
        }
    }
}
