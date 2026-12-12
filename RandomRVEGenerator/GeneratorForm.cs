#nullable enable

using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using FDEMCore;

namespace RandomRVEGenerator;

internal sealed partial class GeneratorForm : Form
{
    // The initial setup uses the shipped RandomRVEGenerator_ExampleNoOverlaps case.
    private readonly NumericUpDown radius = Number(3m, 0.00001m, 1_000_000m, 5, 0.1m);
    private readonly NumericUpDown volumeFraction = Number(55m, 0.01m, 100m, 2, 1m);
    private readonly NumericUpDown fiberCount = Number(50m, 1m, 46_340m, 0, 1m);
    private readonly NumericUpDown aspectRatio = Number(1m, 0.001m, 1_000m, 3, 0.1m);
    private readonly NumericUpDown spacing = Number(0.4m, 0m, 1_000_000m, 5, 0.1m);
    private readonly NumericUpDown subdivision = Number(7m, 1m, 46_340m, 0, 1m);
    private readonly NumericUpDown placementMargin = Number(0.61m, 0m, 1_000m, 4, 0.05m);
    private readonly CheckBox gridToggle = new() { Text = "Show Placement Grid", AutoSize = true, Checked = true, Enabled = false };
    private readonly ComboBox boundaryY = Choice("Periodic", "Solid");
    private readonly ComboBox boundaryZ = Choice("Periodic", "Solid");
    private readonly ComboBox countMode = Choice("Total fibers", "Rows");
    private readonly ComboBox sizingMode = Choice("Aspect ratio", "Fixed height");
    private readonly NumericUpDown cellHeight = Number(1m, 0.00000001m, decimal.MaxValue, 5, 0.05m);
    private readonly CheckBox noOverlaps = new() { Text = "Disallow overlaps", AutoSize = true };
    private readonly Button seed = new() { Text = "S&eed Packing", AutoSize = true };
    private readonly Button relax = new() { Text = "&Run Relaxation", AutoSize = true, Enabled = false };
    private readonly Button save = new() { Text = "&Save Packing…", AutoSize = true, Enabled = false };
    private readonly ToolStripMenuItem fileMenu = new("&File");
    private readonly TextBox workingFolderDisplay = new()
    {
        ReadOnly = true, Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, BackColor = SystemColors.Control
    };
    private readonly PackingPreview preview = new() { Dock = DockStyle.Fill };
    private readonly Label status = new()
    {
        AutoEllipsis = true, Dock = DockStyle.Fill, Text = "Seed a packing to begin.", TextAlign = ContentAlignment.MiddleLeft
    };
    private readonly ToolTip tips = new() { AutoPopDelay = 20000 };
    private readonly Label[] values = new Label[10];
    private readonly TabControl settingsTabs = new()
    {
        Dock = DockStyle.Fill, Multiline = true, Padding = new Point(4, 3)
    };
    private readonly GroupBox previewGroup;
    private readonly string journalPath;
    private readonly Label radiusLabel;
    private readonly Label countLabel;
    private readonly Label aspectRatioLabel;
    private readonly Label cellHeightLabel;
    private string workingFolder = Environment.CurrentDirectory;
    private string? inputName;
    private RandomRVEInputDocument? inputDocument;
    private SeededPacking? pendingSeed;
    private PackingRun? latestRun;
    private CancellationTokenSource? relaxationStop;

    public GeneratorForm(string journalPath)
    {
        this.journalPath = journalPath;
        Text = "Random RVE Generator";
        ClientSize = new Size(1040, 740);
        MinimumSize = new Size(890, 690);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 2, RowCount = 4
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 304));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(layout);
        AddFileMenu();

        var geometry = SettingsFields();
        radiusLabel = AddInput(geometry, "Fiber radius", radius, InputHelp.FiberRadius);
        AddInput(geometry, "Target fraction (%)", volumeFraction, InputHelp.TargetFraction,
            helpName: "Target fiber volume fraction");
        AddInput(geometry, "Count mode", countMode, InputHelp.CountMode);
        countLabel = AddInput(geometry, "Fiber count", fiberCount, InputHelp.FiberCount,
            indent: 1, helpName: "Fiber count or rows");
        AddInput(geometry, "Cell sizing", sizingMode, InputHelp.CellSizing);
        aspectRatioLabel = AddInput(geometry, "Height / width", aspectRatio, InputHelp.AspectRatio,
            indent: 1, helpName: "Cell aspect ratio");
        cellHeightLabel = AddInput(geometry, "Fixed height (Z)", cellHeight, InputHelp.CellHeight,
            indent: 1, helpName: "Fixed cell height");
        AddInput(geometry, "Y boundary", boundaryY, InputHelp.BoundaryY);
        AddInput(geometry, "Z boundary", boundaryZ, InputHelp.BoundaryZ);
        AddWallClearance(geometry);
        AddMixtureEditor(geometry);

        var seeding = SettingsFields();
        AddInput(seeding, "Placement subdivision", subdivision, InputHelp.PlacementSubdivision);
        AddInput(seeding, "Placement margin", placementMargin, InputHelp.PlacementMargin);

        settingsTabs.TabPages.Add(SettingsTab("Geometry", geometry));
        settingsTabs.TabPages.Add(SettingsTab("Seeding", seeding));
        settingsTabs.TabPages.Add(CreateRelaxationTab());
        settingsTabs.TabPages.Add(CreateBatchTab());

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(2, 3, 2, 3)
        };
        foreach (Button action in new[] { seed, relax, save })
        {
            action.Margin = new Padding(1, 3, 1, 3);
            actions.Controls.Add(action);
        }
        var settingsLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        settingsLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        settingsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        settingsLayout.Controls.Add(settingsTabs, 0, 0);
        settingsLayout.Controls.Add(actions, 0, 1);
        var sidebar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0)
        };
        sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        sidebar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var settingsGroup = Group("Settings", settingsLayout);
        settingsGroup.Padding = new Padding(4, 6, 4, 8);
        sidebar.Controls.Add(settingsGroup, 0, 0);
        sidebar.Controls.Add(CreateStatisticsGroup(), 0, 1);
        layout.Controls.Add(sidebar, 0, 0);

        var previewLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        previewLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        previewLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        previewLayout.Controls.Add(CreatePreviewOptions(), 0, 0);
        previewLayout.Controls.Add(preview, 0, 1);
        preview.ShowPlacementGrid = gridToggle.Checked;
        gridToggle.CheckedChanged += (_, _) => preview.ShowPlacementGrid = gridToggle.Checked;
        previewGroup = Group("Preview", previewLayout);
        layout.Controls.Add(previewGroup, 1, 0);

        AddFooter(layout, CreateStatusRow(), 1);
        workingFolderDisplay.AccessibleName = "Working folder";
        SetWorkingFolder(workingFolder);
        AddFooter(layout, workingFolderDisplay, 2);
        var history = new TextBox
        {
            ReadOnly = true, Dock = DockStyle.Fill, BorderStyle = BorderStyle.None,
            Text = journalPath, AccessibleName = "Run history CSV location", BackColor = SystemColors.Control
        };
        AddFooter(layout, history, 3);

        foreach (NumericUpDown number in new[] { radius, volumeFraction, fiberCount, aspectRatio, cellHeight, spacing, subdivision, placementMargin })
            number.ValueChanged += (_, _) => InvalidateSeed();
        boundaryY.SelectedIndexChanged += (_, _) => InvalidateSeed();
        boundaryZ.SelectedIndexChanged += (_, _) => InvalidateSeed();
        noOverlaps.CheckedChanged += (_, _) => InvalidateSeed();
        countMode.SelectedIndexChanged += (_, _) => GeometryModeChanged();
        sizingMode.SelectedIndexChanged += (_, _) => GeometryModeChanged();
        UpdateGeometryModes();
        seed.Click += async (_, _) => await SeedAsync();
        relax.Click += async (_, _) =>
        {
            if (relaxationStop is { } request)
            {
                request.Cancel();
                relax.Enabled = false;
                SetStatus("Stopping after the current step…");
            }
            else
            {
                await RelaxAsync();
            }
        };
        save.Click += (_, _) => SavePacking();
        AcceptButton = seed;
    }

    private async Task SeedAsync()
    {
        try
        {
            var options = ReadOptions();
            pendingSeed = null;
            latestRun?.Dispose();
            latestRun = null;
            ShowResult(null);
            relax.Enabled = false;
            SetBusy(true);
            SetStatus("Placing fibers…");
            SeededPacking seeded = await Task.Run(() =>
            {
                long start = Stopwatch.GetTimestamp();
                RandomPack packing = RandomRVEGenerationService.SeedPacking(options);
                if (!double.IsFinite(packing.Width) || !double.IsFinite(packing.Height) ||
                    packing.Width <= 0 || packing.Height <= 0)
                    throw new InvalidOperationException("The generator returned invalid cell dimensions.");

                return new SeededPacking(packing, options, Stopwatch.GetElapsedTime(start));
            });

            ShowPackingPreview(seeded.Packing, isSeed: true);
            previewGroup.Text = "Preview — Initial placement";
            pendingSeed = seeded;
            relax.Enabled = true;
            SetStatus("Inspect the layout, seed again for a new one, or choose Run Relaxation.");
        }
        catch (Exception ex)
        {
            SetStatus($"Seeding failed. {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void InvalidateSeed()
    {
        if (pendingSeed == null)
            return;

        pendingSeed = null;
        relax.Enabled = false;
        ShowResult(null);
        SetStatus("Settings changed. Seed a new packing.");
    }

    private async Task RelaxAsync()
    {
        if (!radiusMixture.EndEdit())
        {
            SetStatus("Finish editing the radius mixture.");
            return;
        }
        ValidateChildren();
        if (pendingSeed is not { } seeded)
            return;

        using var request = new CancellationTokenSource();
        relaxationStop = request;
        pendingSeed = null;
        SetBusy(true);
        relax.Text = "S&top Relaxation";
        relax.Enabled = true;
        SetStatus("Relaxing the displayed packing…");
        var run = new PackingRun(seeded.Options);
        bool recordHistory = recordHistoryToggle.Checked;
        RelaxationPlayback playback = StartPlayback(seeded.Packing, seeded.Options.NMaxSteps);
        try
        {
            await Task.Run(() => run.Relax(seeded.Packing, seeded.Duration, request.Token, playback.ObserveStep, recordHistory));
            relax.Enabled = false;
            FinishPlayback(run, playback.LastStep);
            ShowRunPreview(run);
            string outcome = run.StoppedEarly ? $"Relaxation stopped early at step {run.RelaxationSteps:N0}." :
                $"Packing seeded and relaxed in {run.Duration.TotalSeconds:F2} s.";
            if (run.Packing != null)
                SetStatus(outcome + " Calculating statistics…");

            await Task.Run(() =>
            {
                run.Measure();
                try
                {
                    RunJournal.Append(journalPath, run);
                }
                catch (Exception ex)
                {
                    run.JournalError = ex;
                }
            });

            latestRun = run;
            ShowRunResults(run);
            string message = run.GenerationError != null ? $"Relaxation failed. {run.GenerationError}" : outcome;
            if (run.MetricsError != null)
                message += $" Local statistics unavailable. {run.MetricsError}";
            message += run.JournalError == null ? " Run recorded." :
                $" Run log could not be saved. {run.JournalError.Message}";
            if (run.HistoryError is { } historyError)
                message += $" Relaxation history could not be recorded. {historyError}";
            SetStatus(message);
        }
        finally
        {
            if (!ReferenceEquals(latestRun, run))
                run.Dispose();
            playbackTimer.Stop();
            currentPlayback = null;
            relaxationStop = null;
            relax.Text = "&Run Relaxation";
            relax.Enabled = false;
            SetBusy(false);
        }
    }

    private RandomRVEGenerationOptions ReadOptions()
    {
        var options = inputDocument?.CreateOptions() ?? new RandomRVEGenerationOptions
        {
            IsNRowsActuallyNFibers = true
        };

        options.FiberRadius = ReadNumber(radius, options.FiberRadius);
        options.FiberVolumeFraction = ReadNumber(volumeFraction, options.FiberVolumeFraction, 100);
        options.NRows = (int)fiberCount.Value;
        options.IsNRowsActuallyNFibers = countMode.SelectedIndex == 0;
        options.RVEHOverW = ReadNumber(aspectRatio, options.RVEHOverW);
        if (sizingMode.SelectedIndex == 1)
            options.RVEThickness = ReadNumber(cellHeight, options.RVEThickness);
        else if (options.RVEThickness > 0)
            options.RVEThickness = -1;
        options.MinSpacingBetweenFibers = ReadNumber(spacing, options.MinSpacingBetweenFibers);
        options.NFibersPerSquare = (int)subdivision.Value;
        options.SquareMargin = ReadNumber(placementMargin, options.SquareMargin);
        options.SolidBoundaryY = boundaryY.SelectedIndex == 1;
        options.SolidBoundaryZ = boundaryZ.SelectedIndex == 1;
        options.DoNotAllowOverlaps = noOverlaps.Checked;
        ReadAdvancedOptions(options);
        return options;
    }

    private static double ReadNumber(NumericUpDown control, double original, int scale = 1)
    {
        // Preserve the loaded double when the decimal control still has its imported value.
        decimal displayed = control.Value;
        return displayed == (decimal)(original * scale) ? original : (double)(displayed / scale);
    }

    private sealed record SeededPacking(RandomPack Packing, RandomRVEGenerationOptions Options, TimeSpan Duration);

    private void ShowResult(PackingRun? run)
    {
        relaxationStatus.Visible = false;
        ShowRunPreview(run);
        ShowRunResults(run);
    }

    private void ShowRunPreview(PackingRun? run)
    {
        ShowPackingPreview(run?.Packing);
        previewGroup.Text = run?.Packing == null ? "Preview" : run.StoppedEarly
            ? $"Preview — Stopped early at step {run.RelaxationSteps:N0}"
            : "Preview — Relaxed packing";
    }

    private void ShowRunResults(PackingRun? run)
    {
        var packing = run?.Packing;
        save.Enabled = packing != null;
        exportPackFile.Enabled = packing != null;
        exportStatistics.Enabled = packing != null;
        exportRelaxationHistory.Enabled = packing != null && run?.History != null;
        if (packing == null || run == null)
        {
            foreach (Label value in values)
                value.Text = "—";
            return;
        }

        var metrics = run.Metrics;
        values[0].Text = run.Options.FiberVolumeFraction.ToString("P2");
        values[1].Text = packing.FVolFraction.ToString("P2");
        values[2].Text = packing.LFibers.Count.ToString("N0");
        values[3].Text = $"{packing.Width:G5} × {packing.Height:G5}";
        values[4].Text = metrics?.VfMedian.ToString("P2") ?? "—";
        values[5].Text = metrics?.VfIqr.ToString("P2") ?? "—";
        values[6].Text = metrics?.FCAreaDensity.ToString("P2") ?? "—";
        values[7].Text = metrics?.MRCAreaDensity.ToString("P2") ?? "—";
        values[8].Text = metrics?.FCNumberDensity.ToString("G4") ?? "—";
        values[9].Text = metrics?.MRCNumberDensity.ToString("G4") ?? "—";
    }

    private void ShowPackingPreview(RandomPack? packing, bool isSeed = false)
    {
        preview.ShowPacking(packing, isSeed);
        exportMenu.Enabled = packing != null;
        var grid = packing?.PlacementGrid;
        gridToggle.Enabled = grid != null;
        gridToggle.Text = grid == null ? "Show Placement Grid" :
            $"Show Placement Grid ({grid.Subdivisions} × {grid.Subdivisions})";
    }

    private void AddFileMenu()
    {
        var menu = new MenuStrip { Dock = DockStyle.Top };
        var loadInput = new ToolStripMenuItem("&Load Input File…", null, (_, _) => ChooseInputFile())
        {
            ShortcutKeys = Keys.Control | Keys.O
        };
        var saveInput = new ToolStripMenuItem("&Save Input File…", null, (_, _) => ChooseInputDestination())
        {
            ShortcutKeys = Keys.Control | Keys.S
        };
        AddExportItems();
        fileMenu.DropDownItems.AddRange([loadInput, saveInput, exportMenu, new ToolStripSeparator(),
            new ToolStripMenuItem("Change &Working Folder…", null, (_, _) => ChangeWorkingFolder())]);
        menu.Items.Add(fileMenu);
        MainMenuStrip = menu;
        Controls.Add(menu);
    }

    private void ChooseInputFile()
    {
        using var dialog = UseWorkingFolder(new OpenFileDialog
        {
            Title = "Load Input File", Filter = "Generator input (*.txt)|*.txt"
        });
        if (dialog.ShowDialog(this) == DialogResult.OK)
            LoadInputFile(dialog.FileName);
    }

    private void LoadInputFile(string path)
    {
        try
        {
            RandomRVEInputDocument document = RandomRVEInputDocument.Load(path);
            RandomRVEGenerationOptions options = document.CreateOptions();
            ApplyInput(options, document.CreateFileOptions());
            inputDocument = document;
            inputName = Path.GetFileName(path);
            SetStatus($"Loaded {inputName}. Choose Seed Packing when ready.");
        }
        catch (Exception ex)
        {
            SetStatus($"Input file could not be loaded. {ex.Message}");
        }
    }

    private void ApplyInput(RandomRVEGenerationOptions options, RandomRVEFileOptions fileOptions)
    {
        if ((options.MultipleRadii == null && options.FiberRadius <= 0) || options.FiberVolumeFraction <= 0 ||
            (options.RVEThickness <= 0 && options.RVEHOverW <= 0) || options.NRows <= 0 || options.NFibersPerSquare <= 0)
            throw new FormatException("Radius, target fraction, size, and placement subdivision must be positive.");

        // Convert before editing the form so an invalid input leaves the current packing available.
        (NumericUpDown Control, decimal Value)[] numbers =
        [
            (radius, (decimal)options.FiberRadius), (volumeFraction, (decimal)(100 * options.FiberVolumeFraction)),
            (fiberCount, options.NRows), (aspectRatio, (decimal)options.RVEHOverW),
            (cellHeight, (decimal)(options.RVEThickness > 0 ? options.RVEThickness : 1.0)),
            (spacing, (decimal)options.MinSpacingBetweenFibers), (subdivision, options.NFibersPerSquare),
            (placementMargin, (decimal)options.SquareMargin),
            (wallClearance, (decimal)options.MinSpacingBetweenFiberAndSolidBoundary),
            (contactDamping, (decimal)options.ContactDampingCoeff),
            (globalDamping, (decimal)options.GlobalDampingCoeff),
            (dampingIncrement, (decimal)options.IncreasingDampingCoeff),
            (maxSteps, options.NMaxSteps), (undampedSteps, options.NUndampedSteps),
            (kineticCutoff, (decimal)(options.PerKETol * 100)),
            (repetitions, options.NRepetitions),
            (crossPlyThickness, (decimal)(fileOptions.CrossPlyThickness ?? 1.0))
        ];

        pendingSeed = null;
        latestRun?.Dispose();
        latestRun = null;
        relax.Enabled = false;
        ShowResult(null);

        foreach (var (control, value) in numbers)
        {
            control.Minimum = Math.Min(control.Minimum, value);
            control.Maximum = Math.Max(control.Maximum, value);
            control.DecimalPlaces = Math.Max(control.DecimalPlaces, (decimal.GetBits(value)[3] >> 16) & 0xff);
            control.Value = value;
        }

        LoadRadiusMixture(options);
        countMode.SelectedIndex = options.IsNRowsActuallyNFibers ? 0 : 1;
        sizingMode.SelectedIndex = options.RVEThickness > 0 ? 1 : 0;
        UpdateGeometryModes();
        LoadBatchOptions(fileOptions);
        boundaryY.SelectedIndex = options.SolidBoundaryY ? 1 : 0;
        boundaryZ.SelectedIndex = options.SolidBoundaryZ ? 1 : 0;
        noOverlaps.Checked = options.DoNotAllowOverlaps;
    }

    private void GeometryModeChanged()
    {
        UpdateGeometryModes();
        InvalidateSeed();
    }

    private void UpdateGeometryModes()
    {
        bool fixedHeight = sizingMode.SelectedIndex == 1;
        SetInputVisibility(aspectRatioLabel, aspectRatio, !fixedHeight);
        SetInputVisibility(cellHeightLabel, cellHeight, fixedHeight);
        countLabel.Text = countMode.SelectedIndex == 0 ? "Fiber count" : "Fiber rows";
        fiberCount.AccessibleName = countLabel.Text;
    }

    private void ChooseInputDestination()
    {
        using var dialog = UseWorkingFolder(new SaveFileDialog
        {
            Title = "Save Input File", Filter = "Generator input (*.txt)|*.txt", DefaultExt = "txt",
            AddExtension = true, FileName = inputName ?? "RandomRVEInput.txt"
        });
        if (dialog.ShowDialog(this) == DialogResult.OK)
            SaveInputFile(dialog.FileName);
    }

    private void SaveInputFile(string path)
    {
        try
        {
            var options = ReadOptions();
            options.NRepetitions = (int)repetitions.Value;
            (inputDocument ?? RandomRVEInputDocument.Create()).Save(path, options, ReadBatchOptions());
            inputName = Path.GetFileName(path);
            SetStatus($"Input file saved to {path}");
        }
        catch (Exception ex)
        {
            SetStatus($"Input file could not be saved. {ex.Message}");
        }
    }

    private void ChangeWorkingFolder()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Choose the working folder for generator files",
            UseDescriptionForTitle = true,
            SelectedPath = workingFolder
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            SetWorkingFolder(dialog.SelectedPath);
    }

    private void SetWorkingFolder(string path)
    {
        workingFolder = Path.GetFullPath(path);
        workingFolderDisplay.Text = $"Working folder  {workingFolder}";
        tips.SetToolTip(workingFolderDisplay, workingFolder);
    }

    private T UseWorkingFolder<T>(T dialog) where T : FileDialog
    {
        dialog.InitialDirectory = workingFolder;
        dialog.RestoreDirectory = true;
        return dialog;
    }

    private void SetBusy(bool busy)
    {
        settingsTabs.Enabled = !busy;
        recordHistoryToggle.Enabled = !busy;
        seed.Enabled = !busy;
        fileMenu.Enabled = !busy;
    }

    private void SavePacking()
    {
        PackingRun? run = latestRun;
        if (run?.Packing == null)
            return;

        using var dialog = UseWorkingFolder(new SaveFileDialog
        {
            Title = "Save Packing", Filter = "Packing CSV (*.csv)|*.csv", DefaultExt = "csv",
            AddExtension = true, FileName = $"packing_{run.Id:N}.csv"
        });
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            run.SavePacking(dialog.FileName);
            SetStatus($"Packing saved to {dialog.FileName}");
        }
        catch (Exception ex)
        {
            SetStatus($"Packing could not be saved. {ex.Message}");
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!settingsTabs.Enabled && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            SetStatus("The packing task is still in progress.");
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            latestRun?.Dispose();
            playbackTimer.Dispose();
            tips.Dispose();
        }
        base.Dispose(disposing);
    }

    private void SetStatus(string message)
    {
        status.Text = message;
        tips.SetToolTip(status, message);
    }

    private Label AddInput(TableLayoutPanel container, string name, Control control, string definition,
        int indent = 0, string? helpName = null)
    {
        int row = container.RowCount++;
        Label label = LabelFor(name);
        string title = helpName ?? name;
        var caption = HelpBeside(label, title, definition);
        IndentSetting(caption, indent);
        if (control is NumericUpDown)
            control.Anchor = AnchorStyles.Right;
        else
            control.Dock = DockStyle.Fill;
        control.Margin = new Padding(3, 2, 3, 2);
        control.AccessibleName = title;
        SetHelp(control, title, definition);
        container.Controls.Add(caption, 0, row);
        container.Controls.Add(control, 1, row);
        return label;
    }

    private Control AddCheckbox(TableLayoutPanel container, CheckBox option, string definition, int indent = 0)
    {
        Control caption = HelpBeside(option, option.Text, definition);
        AddFullWidth(container, caption, indent);
        return caption;
    }

    private static void SetInputVisibility(Label label, Control input, bool visible)
    {
        label.Parent!.Visible = visible;
        input.Visible = visible;
    }

    private static void AddFullWidth(TableLayoutPanel container, Control control, int indent = 0)
    {
        IndentSetting(control, indent);
        container.Controls.Add(control, 0, container.RowCount++);
        container.SetColumnSpan(control, 2);
    }

    private static void IndentSetting(Control control, int level)
    {
        const int indentPerLevel = 12;
        Padding margin = control.Margin;
        margin.Left += level * indentPerLevel;
        control.Margin = margin;
    }

    private static void AddFooter(TableLayoutPanel layout, Control control, int row)
    {
        layout.Controls.Add(control, 0, row);
        layout.SetColumnSpan(control, 2);
    }

    private static Label LabelFor(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(3, 4, 3, 4) };

    private static GroupBox Group(string title, Control content)
    {
        var group = new GroupBox { Text = title, Dock = DockStyle.Fill, Padding = new Padding(9, 6, 9, 8) };
        group.Controls.Add(content);
        return group;
    }

    private static NumericUpDown Number(decimal value, decimal minimum, decimal maximum, int decimals, decimal increment) =>
        new()
        {
            Minimum = minimum, Maximum = maximum, Value = value, DecimalPlaces = decimals, Increment = increment,
            Width = 88, TextAlign = HorizontalAlignment.Right
        };

    private static ComboBox Choice(params string[] items)
    {
        var choice = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        choice.Items.AddRange(items);
        choice.SelectedIndex = 0;
        return choice;
    }
}
