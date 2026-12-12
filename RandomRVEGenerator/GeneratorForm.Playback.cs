#nullable enable

using System;
using System.Drawing;
using System.Windows.Forms;
using FDEMCore;

namespace RandomRVEGenerator;

internal sealed partial class GeneratorForm
{
    private readonly CheckBox livePreviewToggle = new() { Text = "Live preview", AutoSize = true, Checked = true };
    private readonly CheckBox recordHistoryToggle = new() { Text = "Record relaxation history", AutoSize = true };
    private readonly ProgressBar relaxationProgress = new()
    {
        Size = new Size(144, 14), Anchor = AnchorStyles.None, Margin = new Padding(8, 0, 0, 0),
        AccessibleName = "Relaxation step progress"
    };
    private readonly Label relaxationProgressLabel = new()
    {
        AutoSize = true, Margin = Padding.Empty, Anchor = AnchorStyles.None
    };
    private readonly FlowLayoutPanel relaxationStatus = new()
    {
        AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Visible = false
    };
    private readonly Timer playbackTimer = new() { Interval = 50 };
    private RelaxationPlayback? currentPlayback;

    private Control CreatePreviewOptions()
    {
        var options = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = Padding.Empty };
        var gridOption = HelpBeside(gridToggle, "Placement grid", InputHelp.PlacementGrid);
        gridOption.Margin = new Padding(0, 0, 10, 0);
        options.Controls.Add(gridOption);
        options.Controls.Add(HelpBeside(livePreviewToggle, "Live preview", InputHelp.LivePreview));
        options.Controls.Add(HelpBeside(recordHistoryToggle, "Record relaxation history", InputHelp.RecordInteractiveHistory));
        livePreviewToggle.CheckedChanged += (_, _) =>
        {
            if (currentPlayback is { } playback)
                playback.CaptureFrames = livePreviewToggle.Checked;
        };
        playbackTimer.Tick += (_, _) => UpdatePlayback();
        return options;
    }

    private Control CreateStatusRow()
    {
        relaxationStatus.Controls.Add(relaxationProgressLabel);
        relaxationStatus.Controls.Add(relaxationProgress);
        var row = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, Margin = Padding.Empty };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.Controls.Add(status, 0, 0);
        row.Controls.Add(relaxationStatus, 1, 0);
        return row;
    }

    private RelaxationPlayback StartPlayback(RandomPack packing, int maxSteps)
    {
        var playback = new RelaxationPlayback(packing, livePreviewToggle.Checked);
        currentPlayback = playback;
        relaxationProgress.Maximum = Math.Max(1, maxSteps);
        relaxationProgress.Value = 0;
        relaxationProgressLabel.Text = $"Step 0 / {maxSteps:N0}";
        relaxationStatus.Visible = true;
        previewGroup.Text = "Preview — Relaxation in progress";
        playbackTimer.Start();
        return playback;
    }

    private void UpdatePlayback()
    {
        if (currentPlayback?.TakeLatest() is not { } update)
            return;

        relaxationProgress.Value = Math.Min(update.Step, relaxationProgress.Maximum);
        string pass = update.Pass == 2 ? "Overlap retry · " : "";
        relaxationProgressLabel.Text = $"{pass}Step {update.Step:N0} / {relaxationProgress.Maximum:N0}";
        if (livePreviewToggle.Checked && update.Frame is { } frame)
            preview.ShowLiveFrame(frame);
    }

    private void FinishPlayback(PackingRun run, (int Pass, int Step) lastStep)
    {
        playbackTimer.Stop();
        currentPlayback = null;
        if (run.Packing == null)
        {
            relaxationStatus.Visible = false;
            return;
        }

        relaxationProgress.Value = run.StoppedEarly
            ? Math.Min(lastStep.Step, relaxationProgress.Maximum)
            : relaxationProgress.Maximum;
        string outcome = run.StoppedEarly ? "Stopped early" : "Complete";
        relaxationProgressLabel.Text = $"{outcome} · {run.RelaxationSteps:N0} steps";
    }
}
