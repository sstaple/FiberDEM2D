# FiberDEM2D Random RVE Generator

The Random RVE Generator creates two-dimensional representative volume elements (RVEs) for parallel fiber composites. The Windows app lets you inspect the initial fiber placement, watch the packing relax, and save the geometry and measured statistics.

## Student quick start

1. Download and run the Windows x64 MSI from the latest release. It installs for your Windows user account and includes the .NET 10 Desktop Runtime. The MSI is unsigned, so Windows may show a publisher warning. [Latest release](https://github.com/sstaple/FiberDEM2D/releases/latest)
2. Open **Random RVE Generator** from the Start menu. Choose **File → Change Working Folder** and select a folder you can write to, such as a new `RVE Lab` folder in Documents.
3. Choose **File → Load Input File** and open `RandomRVEGenerator_Example.txt`. Find it in the installer's `Resources` folder at the default location below, or download the example from this repository. The settings should show **50 fibers** and a **55%** target fraction. [Example input](RandomRVEGenerator/RandomRVEGenerator_Example.txt)

   ```text
   %LOCALAPPDATA%\Programs\FiberDEM2D\RandomRVEGenerator\Resources
   ```

4. Click **Seed Packing** to inspect the initial positions. **Show Placement Grid** displays the cells used to place the fibers. Click **Run Relaxation** to watch the fibers settle. The progress bar counts steps in the current pass.
5. When the preview says **Relaxed packing**, check that the statistics show 50 primary fibers and a nominal fiber fraction near 55%. Choose **File → Export → Pack File** and save the CSV in your working folder. Each seeding run draws new positions, so your arrangement can differ from a classmate's.

## Preview, statistics, and saved files

- **Seed Packing** creates a new arrangement. **Run Relaxation** starts from the arrangement in the seed preview. If you edit geometry, seeding, or relaxation settings after seeding, seed again before running.
- **Live preview** controls frame updates while the solver runs. **Stop Relaxation** finishes the active step and keeps that packing available for inspection and saving. A stopped packing can still contain overlaps.
- The dotted rectangle marks the RVE boundary. Darker gray circles are periodic copies of primary fibers at the edges. The placement grid describes the initial seeding, and the solver uses a separate grid for contact detection.
- The **Statistics** panel reports the requested and achieved nominal fiber fractions, primary fiber count, cell dimensions, median and interquartile range of local fiber fraction, and the area and count statistics for fiber-rich and matrix-rich clusters. Nominal fiber fraction sums the full areas of the primary circles, including each circle's share of any overlapping area. Hover over or click an ⓘ for names, definitions, and applicable units.
- **File → Save Input File** writes a reusable settings `.txt` file.
- The GUI appends relaxation results to `%LOCALAPPDATA%\FiberDEM2D\RandomRVEGenerator\runs-v2.csv`. Its path appears at the bottom of the window. The log records settings, measurements, completed steps, and run status, including `stopped_early`.

## Export from the preview

Use **File → Export** for the packing shown in the preview.

- **Pack File** writes the Y and Z centers, radii, periodic images, cell boundary, and primary fiber count after relaxation finishes or stops. Stopped packing files also record the stop status and step count.
- **FxT Mesh** exports the displayed seed or relaxed packing, including a packing stopped early. Choose an element family and an output folder. A solid Z boundary allows optional cross-ply layers and a layer thickness. The deck folder contains `nodes.fxt`, `elements.fxt`, and periodic boundary data when available.
- **Statistics** writes a single CSV row with the current run's settings, measured statistics, run status, and step count.
- **Relaxation History** writes the seed layout, sampled steps, and the exact final or stopped layout. Before clicking **Run Relaxation**, check **Record relaxation history** beside **Live preview**. For each recorded frame, the packing solver's cell-average stress components (`S11`, `S22`, `S33`, `S23`, `S13`, `S12`) repeat on its fiber rows. If you stop before the solver initializes, stress fields are blank. The export is greyed out for runs made with recording off.

## Settings reference

Use one consistent length unit for fiber radii, cell dimensions, gaps, and layer thicknesses. The manual and bundled example use micrometers (µm). Click the ⓘ beside a control for its detailed definition.

### Geometry

| GUI setting | Input key | Meaning |
| --- | --- | --- |
| Fiber radius | `r` | Radius in length units. The file still requires this entry when the radius mixture is enabled. |
| Target fraction (%) | `Vf` | Total nominal fiber area divided by cell area. Enter 55 in the GUI or 0.55 in the file for a 55% target. |
| Count mode and Fiber count or Fiber rows | `IsNRowsActuallyNFibers`, `nRows` | **Total fibers** uses the entered whole number directly. **Rows** squares it, so 6 rows gives 36 fibers. |
| Cell sizing | `RVEHoverW`, `RVEThickness` | In **Aspect ratio** mode, height ÷ width is dimensionless and 1 gives a square. In **Fixed height** mode, set the Z height in length units and the generator calculates the Y width. A positive `RVEThickness` selects fixed height in the input file. |
| Y boundary and Z boundary | `BoundaryTypes` | Choose periodic or solid walls separately for each axis. In the file, `p/s` means periodic Y and solid Z. |
| Wall clearance | `MinBoundarySpacing` | Distance in length units by which each solid wall is moved inward during relaxation. The packing uses the original cell dimensions. |
| Use radius mixture | `MultipleRadii` | Enter radius classes and shares by fiber count. Shares should total 100. The generator samples radii at random and sizes the cell using the realized radii. File example `1/2/4/6, 40/30/15/15`. |

### Seeding

| GUI setting | Input key | Meaning |
| --- | --- | --- |
| Placement subdivision | `FPerSquare` | A whole number that roughly represents the square root of the number of fibers per placement cell. For 100 fibers, a value of 5 gives a 2 × 2 placement grid. Leftover fibers are sampled across the full seeding area. |
| Placement margin | `Margin` | Dimensionless multiplier of the largest fiber radius. The resulting length is the inset on each side of a placement cell for fiber centers. |

### Relaxation

| GUI setting | Input key | Meaning |
| --- | --- | --- |
| Min. fiber spacing | `MinSpacing` | Target surface gap in length units. The solver temporarily adds half the gap to each radius and exports the physical radii. |
| Disallow overlaps | `DoNotAllowOverlaps` | Checks for overlap at the physical radii after relaxation. The solver retries once if needed and reports a failure if overlaps persist. |
| Contact damping | `ConDamp` | Dimensionless multiplier that damps relative motion between touching fibers. |
| Global damping | `GlobDamp` | Dimensionless multiplier for damping individual fiber motion. |
| Damping increment | `IncrDamp` | Controls the global damping ramp. After the undamped steps, smaller positive values give larger trial increments at a given step. |
| Max relaxation steps | `MaxSteps` | Solver-step limit per relaxation pass. An overlap retry has its own pass limit. |
| Undamped steps | `UndampedSteps` | Number of steps before global damping ramps up. Contact damping applies during these steps. |
| Energy cutoff (%) | `perKECutoff` | A pass can end when kinetic energy drops below this share of its peak. A GUI value of 1% corresponds to 0.01 in the file. |

## Input files and batch runs

Use **File → Load Input File** to populate the GUI. To generate multiple packings using the current settings, choose **File → Run as Batch…**, set the number of repetitions and desired outputs, then click **Run Batch…** and choose a folder. The app creates a new folder for the batch outputs and saves a copy of the input file there. Choose **Apply Settings** to keep the batch settings for **File → Save Input File**.

In a `.txt` file, place `r`, `Vf`, `nRows`, and `nRep` first, in that order. Separate each key and value with a tab. Put optional settings after the four required entries. Start comment lines with `**`, use `True` or `False` for flags, and finish with `*END`.

```text
r	3
Vf	0.55
nRows	50
nRep	1
IsNRowsActuallyNFibers	True
MinSpacing	0.4
FPerSquare	7
Margin	0.61
SaveFinalPositions	True
*END
```

Run the input file from PowerShell. You can also pass a directory to process its `.txt` files.

```powershell
& "$env:LOCALAPPDATA\Programs\FiberDEM2D\RandomRVEGenerator\RandomRVEGenerator.exe" ".\my-rve.txt"
```

| Batch setting | Input key | Output |
| --- | --- | --- |
| Repetitions | `nRep` | Number of independent packings generated from the same settings. The bundled example requests 10 in batch mode. |
| Packing CSV | `SaveFinalPositions`, `SaveFinalPositionsWithoutProjections` | Writes final centers and radii, with or without periodic copies according to the selected mode. |
| Record relaxation history | `SaveResults` | Writes a sampled `_All.csv` for playback in PlotFDEM. |
| Save legacy local Vf statistics | `SaveVfStatistics` | Adds the local fraction median, mean, and interquartile range to the batch packing CSV. |
| Save connection plot | `SaveConnectionPlot` | Exports the Delaunay connections used for legacy local statistics. Requires `SaveVfStatistics`. |
| Generate FxT Mesh and Element family | `FxTMesh` | Exports an FxT mesh deck. Codes 2–5 select 2D families and 22–25 select their 2.5D counterparts. |
| Add cross-ply layers and Layer thickness | `CrossPly` | Adds one layer above and one below the mesh along Z, each with the specified thickness in length units. Requires FxT mesh export and solid Z walls. |

For more background on seeding and relaxation, see the [original PDF user manual](RandomRVEGenerator/RandomRVEGenerator_UsersManual_v6.pdf).

## Citing this work

The user manual asks users to cite the following papers when using the generator in a publication.

- Husseini, J. F., Pineda, E. J., and Stapleton, S. E. (2023). “Generation of artificial 2-D fiber reinforced composite microstructures with statistically equivalent features.” *Composites Part A*, 164, 107260. [DOI](https://doi.org/10.1016/j.compositesa.2022.107260)
- Stapleton, S. E., Appel, L., Simon, J.-W., and Reese, S. (2016). “Representative volume element for parallel fiber bundles: Model and size convergence.” *Composites Part A*, 87, 170–185. [DOI](https://doi.org/10.1016/j.compositesa.2016.04.018)

## License

Original FiberDEM2D code is available under the [MIT License](LICENSE). Third-party components carry their own terms, including the [LGPL notice in the animation project](animation/animation/License-LGPL.txt). The installer includes bundled dependency notices in its `Licenses` folder.
