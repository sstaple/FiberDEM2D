#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using FDEMCore;

namespace RandomRVEGenerator;

internal sealed partial class GeneratorForm
{
    private readonly NumericUpDown wallClearance = Number(0m, 0m, decimal.MaxValue, 5, 0.05m);
    private readonly NumericUpDown contactDamping = Number(1.9m, 0m, decimal.MaxValue, 4, 0.1m);
    private readonly NumericUpDown globalDamping = Number(0.7m, 0m, decimal.MaxValue, 4, 0.1m);
    private readonly NumericUpDown dampingIncrement = Number(0.001m, 0m, decimal.MaxValue, 6, 0.001m);
    private readonly NumericUpDown maxSteps = Number(2000m, 1m, int.MaxValue, 0, 100m);
    private readonly NumericUpDown undampedSteps = Number(1000m, 0m, int.MaxValue, 0, 100m);
    private readonly NumericUpDown kineticCutoff = Number(1m, 0m, decimal.MaxValue, 4, 0.01m);
    private readonly FlowLayoutPanel mixtureActions = new()
    {
        AutoSize = true, WrapContents = false, Dock = DockStyle.Fill, Margin = new Padding(0)
    };
    private readonly CheckBox useRadiusMixture = new() { Text = "Use radius mixture", AutoSize = true };
    private readonly Button addRadius = new() { Text = "Add Radius", AutoSize = true };
    private readonly Button removeRadius = new() { Text = "Remove", AutoSize = true };
    private readonly Label mixtureTotal = LabelFor("");
    private readonly DataGridView radiusMixture = new()
    {
        AccessibleName = "Fiber radius mixture",
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AllowUserToResizeRows = false,
        RowHeadersVisible = false,
        MultiSelect = false,
        Height = 132,
        Dock = DockStyle.Top
    };
    private bool loadingMixture;

    private void AddMixtureEditor(TableLayoutPanel fields)
    {
        AddCheckbox(fields, useRadiusMixture, InputHelp.RadiusMixture);
        AddMixtureColumn("Radius", "Radius", "Mixture fiber radius", InputHelp.MixtureRadius);
        AddMixtureColumn("Share", "Share (%)", "Mixture share by fiber count", InputHelp.MixtureShare);
        AddFullWidth(fields, radiusMixture, indent: 1);
        mixtureActions.Controls.AddRange([addRadius, removeRadius]);
        AddFullWidth(fields, mixtureActions, indent: 1);
        AddFullWidth(fields, mixtureTotal, indent: 1);

        useRadiusMixture.CheckedChanged += (_, _) =>
        {
            if (useRadiusMixture.Checked && radiusMixture.Rows.Count == 0 && !loadingMixture)
                radiusMixture.Rows.Add(radius.Value.ToString(CultureInfo.CurrentCulture), "100");
            MixtureChanged();
        };
        addRadius.Click += (_, _) =>
        {
            int row = radiusMixture.Rows.Add();
            radiusMixture.CurrentCell = radiusMixture.Rows[row].Cells[0];
            radiusMixture.Focus();
            radiusMixture.BeginEdit(true);
        };
        removeRadius.Click += (_, _) =>
        {
            if (radiusMixture.CurrentRow is { } row)
                radiusMixture.Rows.Remove(row);
        };
        radiusMixture.SelectionChanged += (_, _) =>
            removeRadius.Enabled = useRadiusMixture.Checked && radiusMixture.CurrentRow != null;
        radiusMixture.RowsAdded += (_, _) => MixtureChanged();
        radiusMixture.RowsRemoved += (_, _) => MixtureChanged();
        radiusMixture.CellValueChanged += (_, _) => MixtureChanged();
        UpdateMixtureControls();
    }

    private void AddMixtureColumn(string name, string label, string title, string definition)
    {
        var column = new DataGridViewTextBoxColumn
        {
            Name = name, HeaderText = label + " ⓘ", ToolTipText = HelpText(title, definition),
            SortMode = DataGridViewColumnSortMode.NotSortable
        };
        radiusMixture.Columns.Add(column);
        radiusMixture.ColumnHeaderMouseClick += (_, e) =>
        {
            if (e.ColumnIndex == column.Index && e.Button == MouseButtons.Left)
                ShowHelp(title, definition);
        };
    }

    private void AddWallClearance(TableLayoutPanel geometry)
    {
        Label wallClearanceLabel = AddInput(geometry, "Wall clearance", wallClearance, InputHelp.WallClearance, indent: 1);

        void UpdateWallClearanceVisibility()
        {
            bool hasSolidBoundary = boundaryY.SelectedIndex == 1 || boundaryZ.SelectedIndex == 1;
            SetInputVisibility(wallClearanceLabel, wallClearance, hasSolidBoundary);
            if (wallClearance.Visible && geometry.Parent is TabPage geometryTab)
                geometryTab.ScrollControlIntoView(wallClearance);
        }

        boundaryY.SelectedIndexChanged += (_, _) => UpdateWallClearanceVisibility();
        boundaryZ.SelectedIndexChanged += (_, _) => UpdateWallClearanceVisibility();
        UpdateWallClearanceVisibility();
        wallClearance.ValueChanged += (_, _) => InvalidateSeed();
    }

    private TabPage CreateRelaxationTab()
    {
        var fields = SettingsFields();
        AddInput(fields, "Min. fiber spacing", spacing, InputHelp.MinFiberSpacing, helpName: "Minimum fiber spacing");
        AddCheckbox(fields, noOverlaps, InputHelp.NoOverlaps);
        AddInput(fields, "Contact damping", contactDamping, InputHelp.ContactDamping);
        AddInput(fields, "Global damping", globalDamping, InputHelp.GlobalDamping);
        AddInput(fields, "Damping increment", dampingIncrement, InputHelp.DampingIncrement);
        AddInput(fields, "Max relaxation steps", maxSteps, InputHelp.MaxSteps);
        AddInput(fields, "Undamped steps", undampedSteps, InputHelp.UndampedSteps);
        AddInput(fields, "Energy cutoff (%)", kineticCutoff, InputHelp.KineticCutoff, helpName: "Kinetic energy cutoff");

        foreach (NumericUpDown number in new[] { contactDamping, globalDamping, dampingIncrement,
            maxSteps, undampedSteps, kineticCutoff })
            number.ValueChanged += (_, _) => InvalidateSeed();

        return SettingsTab("Relaxation", fields);
    }

    private static TableLayoutPanel SettingsFields()
    {
        var fields = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(4, 4, 2, 4)
        };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        return fields;
    }

    private static TabPage SettingsTab(string title, TableLayoutPanel fields)
    {
        var tab = new TabPage(title) { AutoScroll = true };
        tab.Controls.Add(fields);
        return tab;
    }

    private void MixtureChanged()
    {
        if (loadingMixture)
            return;

        UpdateMixtureControls();
        InvalidateSeed();
    }

    private void UpdateMixtureControls()
    {
        bool enabled = useRadiusMixture.Checked;
        radius.Enabled = !enabled;
        radiusLabel.Text = enabled ? "Fiber radius (mixed)" : "Fiber radius";
        radiusMixture.Enabled = enabled;
        radiusMixture.Visible = enabled;
        mixtureActions.Visible = enabled;
        mixtureTotal.Visible = enabled;
        addRadius.Enabled = enabled;
        removeRadius.Enabled = enabled && radiusMixture.CurrentRow != null;

        double total = 0;
        bool complete = enabled && radiusMixture.Rows.Count > 0;
        if (complete)
        {
            foreach (DataGridViewRow row in radiusMixture.Rows)
            {
                if (!TryReadCell(row.Cells[1], out double share) || share < 0)
                {
                    complete = false;
                    break;
                }
                total += share;
            }
        }

        mixtureTotal.Text = complete && double.IsFinite(total) ? $"Total share  {total:G8}%" : "Total share  —";
    }

    private void LoadRadiusMixture(RandomRVEGenerationOptions options)
    {
        loadingMixture = true;
        try
        {
            radiusMixture.Rows.Clear();
            if (options.MultipleRadii is { } radii)
            {
                for (int i = 0; i < radii.Length; i++)
                {
                    radiusMixture.Rows.Add(radii[i].ToString("R", CultureInfo.CurrentCulture),
                        options.MultipleRadiiPercentages[i].ToString("R", CultureInfo.CurrentCulture));
                }
            }
            useRadiusMixture.Checked = options.MultipleRadii != null;
        }
        finally
        {
            loadingMixture = false;
        }
        UpdateMixtureControls();
    }

    private void ReadAdvancedOptions(RandomRVEGenerationOptions options)
    {
        options.MinSpacingBetweenFiberAndSolidBoundary = ReadNumber(wallClearance,
            options.MinSpacingBetweenFiberAndSolidBoundary);
        options.ContactDampingCoeff = ReadNumber(contactDamping, options.ContactDampingCoeff);
        options.GlobalDampingCoeff = ReadNumber(globalDamping, options.GlobalDampingCoeff);
        options.IncreasingDampingCoeff = ReadNumber(dampingIncrement, options.IncreasingDampingCoeff);
        options.NMaxSteps = (int)maxSteps.Value;
        options.NUndampedSteps = (int)undampedSteps.Value;
        options.PerKETol = ReadNumber(kineticCutoff, options.PerKETol, 100);

        if (!useRadiusMixture.Checked)
        {
            options.MultipleRadii = null;
            options.MultipleRadiiPercentages = null;
            return;
        }

        if (!radiusMixture.EndEdit())
            throw new FormatException("Finish editing the radius mixture.");

        var radii = new List<double>();
        var percentages = new List<double>();
        double total = 0;
        foreach (DataGridViewRow row in radiusMixture.Rows)
        {
            if (!TryReadCell(row.Cells[0], out double value) || value <= 0 ||
                !TryReadCell(row.Cells[1], out double percentage) || percentage < 0)
                throw new FormatException($"Radius mixture row {row.Index + 1} needs a positive radius and a nonnegative share.");

            radii.Add(value);
            percentages.Add(percentage);
            total += percentage;
        }

        if (!double.IsFinite(total) || total <= 0)
            throw new FormatException("Enter a radius mixture with a positive total share.");

        // Some legacy files carry surplus shares after the last radius. Preserve them on unedited saves.
        if (options.MultipleRadii is { } importedRadii && options.MultipleRadiiPercentages is { } importedShares &&
            radii.SequenceEqual(importedRadii) && percentages.SequenceEqual(importedShares.Take(radii.Count)))
            return;

        options.MultipleRadii = radii.ToArray();
        options.MultipleRadiiPercentages = percentages.ToArray();
    }

    private static bool TryReadCell(DataGridViewCell cell, out double value) =>
        double.TryParse(cell.Value?.ToString(), NumberStyles.Float, CultureInfo.CurrentCulture, out value) &&
        double.IsFinite(value);
}
