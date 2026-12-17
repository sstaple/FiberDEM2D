#nullable enable

using System;
using System.Drawing;
using System.Windows.Forms;

namespace RandomRVEGenerator;

internal sealed partial class GeneratorForm
{
    private FlowLayoutPanel HelpBeside(Control caption, string name, string definition)
    {
        var pair = new FlowLayoutPanel
        {
            AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Left, Margin = Padding.Empty
        };
        Padding captionMargin = caption.Margin;
        captionMargin.Right = 0;
        caption.Margin = captionMargin;
        SetHelp(caption, name, definition);
        pair.Controls.Add(caption);
        pair.Controls.Add(CreateInfoButton(name, definition));
        return pair;
    }

    private Button CreateInfoButton(string name, string definition, int width = 20)
    {
        var info = new Button
        {
            Text = "ⓘ", Size = new Size(width, 20), Margin = Padding.Empty, Anchor = AnchorStyles.None,
            FlatStyle = FlatStyle.Flat, ForeColor = SystemColors.HotTrack, UseVisualStyleBackColor = true,
            AccessibleName = name
        };
        info.FlatAppearance.BorderSize = 0;
        SetHelp(info, name, definition);
        info.Click += (_, _) => ShowHelp(name, definition);
        return info;
    }

    private void SetHelp(Control control, string name, string definition)
    {
        control.AccessibleDescription = definition;
        tips.SetToolTip(control, HelpText(name, definition));
    }

    private void ShowHelp(string name, string definition) =>
        MessageBox.Show(this, definition, name, MessageBoxButtons.OK, MessageBoxIcon.Information);

    private static string HelpText(string name, string definition) => name + Environment.NewLine + definition;

    // RandomRVEGenerator_UsersManual_v6.pdf supplies the input terminology. The solver and writers
    // determine the behavior of options added or changed since the manual was published.
    private static class InputHelp
    {
        public const string FiberRadius =
            "Input file key r. Radius of every circular fiber when Use radius mixture is off.\n" +
            "The seed uses the mixture table when that option is on. The input file still carries r.\n\n" +
            "Units are length, typically µm. Use the same length unit for radii, cell sizes, and gaps.";

        public const string TargetFraction =
            "Input file key Vf. Target ratio of total fiber cross-sectional area to cell area.\n" +
            "The generator uses this target to size the cell, then adjusts the size using the actual drawn radii.\n" +
            "The value is nominal, so overlapping circles each contribute their full area.\n\n" +
            "Enter a percentage here. For example, 55% is saved as 0.55 in the input file.";

        public const string CountMode =
            "Input file key IsNRowsActuallyNFibers. Choose how to interpret the next input, nRows.\n" +
            "Total fibers uses the number directly. Rows squares the number. A value of 6 in Rows mode gives 36 fibers.\n" +
            "Placement subdivision separately controls how those fibers are distributed across the seeding grid.";

        public const string FiberCount =
            "Input file key nRows. Enter a positive whole number. In Total fibers mode, it is the number of primary fibers.\n" +
            "In Rows mode, it is the square root of the total. For example, 6 rows gives 36 fibers.\n" +
            "Periodic copies are excluded from this count.";

        public const string CellSizing =
            "Choose how the cell area implied by the radii and target fiber fraction is divided into width Y and height Z.\n" +
            "Aspect ratio uses the height-to-width ratio (RVEHoverW). Fixed cell height sets Z directly (RVEThickness)\n" +
            "and calculates Y from the required area.";

        public const string AspectRatio =
            "Input file key RVEHoverW. Height along Z divided by width along Y.\n" +
            "Use 1 for a square cell, a value above 1 for a taller cell, or a value below 1 for a wider cell.\n" +
            "This ratio is dimensionless and applies in Aspect ratio sizing mode.";

        public const string CellHeight =
            "Input file key RVEThickness. Sets the cell height along Z in Fixed cell height sizing mode.\n" +
            "The generator computes the width along Y from the fiber area and target fiber fraction.\n\n" +
            "Units are length, in the same unit as the fiber radii.";

        public const string BoundaryY =
            "Input file key BoundaryTypes, first entry (Y/Z). Controls both left and right walls along Y.\n" +
            "Periodic wraps a fiber across one wall to the opposite side and shows copies where it crosses.\n" +
            "Solid uses contact walls during relaxation and makes Wall clearance available.";

        public const string BoundaryZ =
            "Input file key BoundaryTypes, second entry (Y/Z). Controls both bottom and top walls along Z.\n" +
            "Periodic wraps a fiber across one wall to the opposite side and shows copies where it crosses.\n" +
            "Solid uses contact walls during relaxation and makes Wall clearance available.\n" +
            "Cross-ply mesh export requires Solid along Z.";

        public const string WallClearance =
            "Input file key MinBoundarySpacing. Moves each solid wall inward by this distance for relaxation.\n" +
            "The saved packing uses the original cell dimensions. This applies to axes set to Solid.\n\n" +
            "Units are length, in the same unit as the fiber radii.";

        public const string RadiusMixture =
            "Input file key MultipleRadii. Draw a radius at random for each primary fiber using the table's count shares.\n" +
            "Enter one positive radius and its share in percent per row. The shares should total 100%.\n" +
            "For example, 60% at radius 2 and 40% at radius 3 gives those probabilities for each draw.\n" +
            "The realized counts can vary. The generator sizes the cell using the radii it actually drew.";

        public const string MixtureRadius =
            "Positive radius for this fiber class in MultipleRadii. Use the same length unit as the single fiber radius\n" +
            "and cell dimensions, typically µm. Each row's Share gives the probability of using its radius.";

        public const string MixtureShare =
            "Percentage of primary fibers expected to have this radius. This is a share by fiber count.\n" +
            "The realized count varies because each radius is drawn at random. The shares should total 100%.\n" +
            "For example, enter 40 for a 40% chance of drawing this radius.";

        public const string PlacementSubdivision =
            "Input file key FPerSquare. A positive whole number that sets the seeding grid scale.\n" +
            "It approximately represents the square root of the number of fibers per placement cell.\n" +
            "Smaller values generally give more cells. For 100 fibers, a value of 5 gives a 2 × 2 grid.\n" +
            "Fibers are placed randomly within each cell. Leftover fibers are drawn across the full seeding area.";

        public const string PlacementMargin =
            "Input file key Margin. Dimensionless multiplier of the largest fiber radius.\n" +
            "The resulting distance insets the allowed fiber-center region on each side of a seeding cell.\n" +
            "For example, a margin of 0.6 with a largest radius of 3 µm gives an inset of 1.8 µm.\n" +
            "Leftover fibers sampled across the full seeding area follow the separate remainder rule.";

        public const string PlacementGrid =
            "Shows the cells and inset used to place the initial fiber centers. It can be viewed on the seeded or relaxed packing.\n" +
            "This is the placement grid. The solver uses its own contact-detection grid.\n" +
            "With a radius mixture, the cell boundary can move when the generator sizes it using the sampled radii.";

        public const string LivePreview =
            "Shows the latest fiber positions while relaxation runs, up to 12 preview updates per second.\n" +
            "Turn it off to skip the preview work while keeping the step progress.\n" +
            "Stop Relaxation keeps the packing at the last completed solver step so you can save it.";

        public const string MinFiberSpacing =
            "Input file key MinSpacing. Target gap between fiber surfaces. The solver temporarily adds half of this\n" +
            "distance to every radius so touching expanded fibers have this gap at their original sizes.\n" +
            "The exported packing uses the original radii. A small positive gap helps when generating a mesh.\n\n" +
            "Units are length, in the same unit as the fiber radii.";

        public const string NoOverlaps =
            "Input file key DoNotAllowOverlaps. After relaxation, checks for contacts that overlap at the original radii.\n" +
            "If overlaps are found, relaxation runs once more from those positions and reports a failure if they remain.\n" +
            "A run stopped by Stop Relaxation keeps its current packing and can still contain overlaps.";

        public const string ContactDamping =
            "Input file key ConDamp. Dimensionless multiplier of the solver's contact damping scale.\n" +
            "It slows the relative motion of two fibers when they touch. Higher values dissipate more energy\n" +
            "during contact and can promote clustering. The manual cautions that very high values can be unstable.";

        public const string GlobalDamping =
            "Input file key GlobDamp. Dimensionless multiplier of the solver's damping scale for individual fibers.\n" +
            "It controls the scale used to set the relaxation time step and how far damping can increase.\n" +
            "Global damping helps settle the packing after the initial undamped steps. The manual cautions against very high values.";

        public const string DampingIncrement =
            "Input file key IncrDamp. Unitless control for the global damping ramp after Undamped steps.\n" +
            "The solver calculates a trial increment as (step − UndampedSteps) / IncrDamp and applies it subject to a time-step check.\n" +
            "For positive values, a smaller setting gives a larger trial increment at the same step.";

        public const string MaxSteps =
            "Input file key MaxSteps. Maximum number of solver steps per relaxation pass.\n" +
            "A pass can finish sooner if the kinetic energy settles or you choose Stop Relaxation.\n" +
            "Disallow overlaps can trigger a second pass with its own limit. Enter a whole number of steps.";

        public const string UndampedSteps =
            "Input file key UndampedSteps. Number of initial solver steps before the global damping ramp begins.\n" +
            "Contact damping still applies during this stage. A longer initial stage gives fibers more time to redistribute.\n" +
            "Enter a whole number of solver steps.";

        public const string KineticCutoff =
            "Input file key perKECutoff. Ends a relaxation pass when kinetic energy drops below this share of its peak.\n" +
            "A higher cutoff can finish sooner and leave a less settled packing.\n\n" +
            "Enter a percentage here. For example, 1% is saved as 0.01 in the input file.";

        public const string Repetitions =
            "Input file key nRep. Number of independently seeded and relaxed packings to generate from the same\n" +
            "settings when running the saved input file in batch. Enter a positive whole number.\n" +
            "Seed Packing and Run Relaxation in this window operate on one packing at a time.";

        public const string PackingCsv =
            "Batch export of final fiber Y/Z coordinates and radii in the model's length units.\n" +
            "With projections includes periodic copies. Primary only writes one row per physical fiber.\n" +
            "Off disables this export unless Save legacy local Vf statistics requests a packing CSV.\n\n" +
            "Input file keys are SaveFinalPositions and SaveFinalPositionsWithoutProjections.";

        public const string GenerateMesh =
            "Input file key FxTMesh. Generate an FxT mesh deck for each relaxed batch packing.\n" +
            "The export writes node coordinates, element connectivity, and periodic node data where available.\n" +
            "Choose the element family below. Cross-ply layers are optional.";

        public const string MeshFamily =
            "The family determines how many geometric nodes each element uses.\n\n" +
            "Type 2 uses 6-node triangles and 8-node quadrilaterals.\n" +
            "Type 3 uses 6-node triangles and 9-node quadrilaterals.\n" +
            "Type 4 uses 9-node triangles and 12-node quadrilaterals.\n" +
            "Type 5 uses 9-node triangles and 16-node quadrilaterals.\n\n" +
            "The 2.5D variants keep the same mesh node counts and use 2.5D element names in the FxT deck.\n" +
            "In an input file, use FxTMesh codes 2–5 for 2D and 22–25 for the corresponding 2.5D families.";

        public const string ParaViewExport =
            "Writes mesh.vtk alongside the FxT deck for viewing in ParaView. The file includes any cross-ply layers in the export.\n" +
            "Color by element_phase to distinguish the matrix, fibers, and cross-ply layers.";

        public const string CrossPly =
            "Input file key CrossPly. Add a layer to both the bottom and the top of the FxT mesh along Z.\n" +
            "Mesh export must be on and the Z boundary must be Solid. Set the thickness of each layer below.";

        public const string CrossPlyThickness =
            "Input file key CrossPly. Thickness of each of the two layers, one below and one above the RVE along Z.\n" +
            "For example, a thickness of 2 µm adds 4 µm to the total height of the exported mesh.\n\n" +
            "Units are length, in the same unit as the fiber radii and cell dimensions.";

        public const string RecordInteractiveHistory =
            "Before Run Relaxation, check this box to record the initial layout, sampled relaxation steps, and the final layout.\n" +
            "The recording includes the last completed step if you choose Stop Relaxation. Recording works with Live preview off.\n" +
            "Use File → Export → Relaxation History to save fiber positions, radii, and cell-average stress components as CSV.";

        public const string RecordHistory =
            "Input file key SaveResults. Write sampled relaxation frames to a batch _Pack_All.csv for PlotFDEM.\n" +
            "The file includes fiber positions, contacts, stress, strain, and boundaries.\n" +
            "Positive Minimum fiber spacing is reflected in the temporary radii in these frames.\n" +
            "This option applies when the saved input file is run in batch.";

        public const string LegacyStatistics =
            "Input file key SaveVfStatistics. Append the median, mean, and interquartile range of local fiber\n" +
            "volume fraction to the batch packing CSV. Values are dimensionless fractions.\n" +
            "This requests a packing CSV even if Packing CSV is Off.";

        public const string ConnectionPlot =
            "Input file key SaveConnectionPlot. Write the Delaunay connections used to calculate legacy local\n" +
            "fiber volume fractions. View the triangulation with PlotFDEM.\n" +
            "This requires Save legacy local Vf statistics and runs during batch export.";
    }
}
