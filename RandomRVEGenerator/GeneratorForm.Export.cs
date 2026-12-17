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
            string path = await Task.Run(() =>
            {
                PreparedFxTMesh prepared = options.Preview ?? BuildFxTMesh(packing, options.Parameters);
                return WriteFxTDeck(prepared, parentFolder, options.IncludeParaView);
            });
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

    private FxTExportOptions? ChooseFxTExportOptions(RandomPack packing)
    {
        using var dialog = new Form
        {
            Text = "Export FxT Mesh",
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            AutoScaleMode = AutoScaleMode.Dpi,
            ClientSize = new Size(740, 580),
            MinimumSize = new Size(560, 460),
            Padding = new Padding(12)
        };

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        dialog.Controls.Add(layout);

        var fields = SettingsFields();
        fields.Dock = DockStyle.Fill;
        layout.Controls.Add(fields, 0, 0);
        var family = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        foreach (MeshChoice elementFamily in meshFamily.Items)
            family.Items.Add(elementFamily);
        family.SelectedIndex = meshFamily.SelectedIndex;
        AddInput(fields, "Element family", family, InputHelp.MeshFamily);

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

        var tabs = new TabControl { Dock = DockStyle.Fill };
        var guideTab = new TabPage("Element Guide");
        var previewTab = new TabPage("Mesh Preview");
        tabs.TabPages.AddRange([guideTab, previewTab]);
        layout.Controls.Add(tabs, 0, 1);

        var diagram = new FxTElementFamilyDiagram { Dock = DockStyle.Fill };
        guideTab.Controls.Add(diagram);
        diagram.ShowFamily((family.SelectedItem as MeshChoice)?.Family);

        var previewLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        previewLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        previewLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        previewLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        previewLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        previewTab.Controls.Add(previewLayout);

        var build = new Button { Text = "Build Preview", AutoSize = true, CausesValidation = false };
        var fit = new Button { Text = "Fit to View", AutoSize = true, Enabled = false };
        var showNodes = new CheckBox { Text = "Show Nodes", AutoSize = true, Anchor = AnchorStyles.Left, Enabled = false };
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
        toolbar.Controls.AddRange([build, fit, showNodes]);
        previewLayout.Controls.Add(toolbar, 0, 0);

        var meshView = new FxTMeshView { Dock = DockStyle.Fill };
        previewLayout.Controls.Add(meshView, 0, 1);
        var previewStatus = new Label { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(6, 4, 6, 4) };
        previewLayout.Controls.Add(previewStatus, 0, 2);

        var next = new Button { Text = "&Choose Folder…", AutoSize = true, CausesValidation = false };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true, CausesValidation = false };
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.RightToLeft,
            Margin = new Padding(0, 8, 0, 0)
        };
        buttons.Controls.AddRange([cancel, next]);
        layout.Controls.Add(buttons, 0, 2);
        dialog.AcceptButton = next;
        dialog.CancelButton = cancel;

        PreparedFxTMesh? prepared = null;
        FxTExportOptions? selected = null;
        bool previewRequested = false;
        bool building = false;

        FxTMeshParameters? ReadParameters()
        {
            if (family.SelectedItem is not MeshChoice choice)
                return null;

            double? layerThickness = solidZ && addCrossPly.Checked ? (double)thickness.Value : null;
            return new FxTMeshParameters(choice.Family, layerThickness);
        }

        void UpdateActions()
        {
            fields.Enabled = !building;
            build.Enabled = !building && family.SelectedItem != null;
            fit.Enabled = showNodes.Enabled = prepared != null;
            cancel.Enabled = !building;
            next.Enabled = !building && family.SelectedItem != null && (!previewRequested || prepared != null);
        }

        void ClearPreview()
        {
            prepared = null;
            meshView.SetDrawing(null);
            meshView.EmptyMessage = "Choose Build Preview to mesh the displayed packing.";
            previewStatus.Text = previewRequested ? "Build a new preview to export with these settings." : "";
        }

        void MeshSettingsChanged()
        {
            ClearPreview();
            UpdateActions();
        }

        family.SelectedIndexChanged += (_, _) =>
        {
            diagram.ShowFamily((family.SelectedItem as MeshChoice)?.Family);
            MeshSettingsChanged();
        };
        addCrossPly.CheckedChanged += (_, _) => MeshSettingsChanged();
        thickness.ValueChanged += (_, _) => MeshSettingsChanged();
        fit.Click += (_, _) => meshView.FitToView();
        showNodes.CheckedChanged += (_, _) => meshView.ShowNodes = showNodes.Checked;

        build.Click += async (_, _) =>
        {
            if (building || !dialog.ValidateChildren() || ReadParameters() is not { } parameters)
                return;

            previewRequested = true;
            building = true;
            ClearPreview();
            meshView.EmptyMessage = "Building mesh preview…";
            previewStatus.Text = "";
            UpdateActions();
            try
            {
                var result = await Task.Run(() =>
                {
                    PreparedFxTMesh mesh = BuildFxTMesh(packing, parameters);
                    return (Prepared: mesh, Drawing: new FxTMeshView.Drawing(mesh.Mesh, parameters.Family));
                });
                prepared = result.Prepared;
                meshView.SetDrawing(result.Drawing);
                previewStatus.Text = $"{prepared.Mesh.Elements.Count:N0} elements, {prepared.Mesh.GlobalNodes.Count:N0} nodes. " +
                    "Scroll to zoom. Drag to pan." +
                    (parameters.Thickness.HasValue ? " Cross-ply layers are shown in teal." : "");
            }
            catch (Exception ex)
            {
                meshView.EmptyMessage = "The mesh preview could not be built.";
                previewStatus.Text = ex.Message;
                meshView.Invalidate();
            }
            finally
            {
                building = false;
                UpdateActions();
            }
        };

        next.Click += (_, _) =>
        {
            if (building || !dialog.ValidateChildren() || ReadParameters() is not { } parameters ||
                (previewRequested && prepared == null))
                return;

            selected = new FxTExportOptions(parameters, includeParaView.Checked, prepared);
            dialog.DialogResult = DialogResult.OK;
        };
        dialog.FormClosing += (_, e) => e.Cancel |= building;
        UpdateActions();
        return dialog.ShowDialog(this) == DialogResult.OK ? selected : null;
    }

    private sealed record FxTMeshParameters(FxTElementFamily Family, double? Thickness);
    private sealed record PreparedFxTMesh(FEMesh Mesh, CellBoundary Boundary);
    private sealed record FxTExportOptions(FxTMeshParameters Parameters, bool IncludeParaView, PreparedFxTMesh? Preview);

    private static PreparedFxTMesh BuildFxTMesh(RandomPack packing, FxTMeshParameters parameters)
    {
        FEMesh mesh = FDEMCore.FxTMesh.FxTMeshGenerator.GenerateFromPack(packing, elementConfig: parameters.Family);
        CellBoundary boundary = packing.Boundary;
        if (parameters.Thickness is double layerThickness)
        {
            // Cross-ply meshing expands the boundary dimensions used in the deck.
            boundary = new CellBoundary((double[])boundary.ODimensions.Clone(), boundaryTypes: packing.BoundaryTypes);
            mesh = CrossPlyMeshAugmenter.AddZCrossPly(mesh, boundary, layerThickness, parameters.Family);
        }

        return new PreparedFxTMesh(mesh, boundary);
    }

    private static string WriteFxTDeck(PreparedFxTMesh prepared, string parentFolder, bool includeParaView)
    {
        string stagingFolder = Path.Combine(parentFolder, $".fxt-{Guid.NewGuid():N}");
        try
        {
            FxTInputDeckWriter.WriteMeshDeck(stagingFolder, prepared.Mesh, prepared.Boundary);
            if (includeParaView)
                VtkLegacyWriter.WriteUnstructuredMesh(Path.Combine(stagingFolder, "mesh"), prepared.Mesh);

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
