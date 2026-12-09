using FDEMCore.FxTMesh.Meshing;

namespace FDEMCore;

/// <summary>Output and meshing directives used by the input-file batch runner.</summary>
public sealed record RandomRVEFileOptions
{
    public bool SaveResults { get; set; }
    public bool SaveFinalPositions { get; set; }
    public bool SaveFinalPositionsWithoutProjections { get; set; }
    public bool SaveVfStatistics { get; set; }
    public bool SaveConnectionPlot { get; set; }
    public FxTElementFamily? MeshFamily { get; set; }
    public double? CrossPlyThickness { get; set; }
}
