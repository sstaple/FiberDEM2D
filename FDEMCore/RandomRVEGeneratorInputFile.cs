
using FDEMCore.FxTMesh;
using FDEMCore.FxTMesh.Meshing;
using FxTMeshGenerator.IO;
using System;
using System.Diagnostics;
using System.IO;


namespace FDEMCore
{
	public class RandomRVEGeneratorInputFile : FDEMCore.InputFile
    {

		#region public members
		public RandomPack Packing;

        //Meshing parameter
        public bool createFxTMesh = false;
        public FxTElementFamily elConfig;
        public bool isCrossPly = false;
        public double crossPlyThickness = 0;
        #endregion

        #region private members
        #endregion

        #region Constructor

        public RandomRVEGeneratorInputFile(string FileName, string DirName) : base(FileName, DirName)
		{
			//This runs the code from input file that just saves the directories
		}

		#endregion

		#region Public Methods
		protected override void ReadInputFile()
		{
			(_, int nRepetitions) = ReadPackingSettings(ReadSettingLine);
			dataRead.Close();
			OutputParameters outParams = new OutputParameters(dirName, false, false, false, false);

            //Now just run them....
            for (int i = 0; i < nRepetitions; i++)
            {
				//Write out an output file for the individual run
				outParams.FileName = sFileName;
				//This only creates indexes if there are more then 1 repetitions.
				outParams.FileIndex = nRepetitions == 1 ? string.Empty : "_" + (i + 1);

				//set the packing: for the random run, this re-sets the packing;
				Packing.SetPacking(outParams);

				if(createFxTMesh)
                {
                    DebugOptions debugOptions = new DebugOptions
                    {
                        Debug = true,
                        Directory = outParams.DirName,
                        FileName = outParams.FileName + outParams.FileIndex
                    };

                    FEMesh myMesh = FxTMesh.FxTMeshGenerator.GenerateFromPack(Packing, debugOptions, null, elConfig);

                    if (isCrossPly)
                    {
                        myMesh = CrossPlyMeshAugmenter.AddZCrossPly(myMesh, Packing.Boundary, crossPlyThickness, elConfig, debugOptions);
                    }

                    FxTInputDeckWriter.WriteMeshDeck(outputDirectory: Path.Combine(dirName, sFileName + outParams.FileIndex + "_FxT"),
                        mesh: myMesh, boundary: Packing.Boundary);
                }
            }
		}

		#endregion

		#region Private Methods
        private string[] ReadSettingLine()
        {
            string[] parts;
            do
            {
                parts = NextLine();
            }
            while (Array.TrueForAll(parts, string.IsNullOrWhiteSpace));

            return parts;
        }

        private (double Radius, int Repetitions) ReadPackingSettings(Func<string[]> nextLine)
        {
            // The four required settings are positional in the original input format.
            double radius = Convert.ToDouble(nextLine()[1]);
            double volumeFraction = Convert.ToDouble(nextLine()[1]);
            int rows = Convert.ToInt32(nextLine()[1]);
            int repetitions = Convert.ToInt32(nextLine()[1]);
            var fiberParameters = new FiberParameters(radius, 1.0, 1.0, 1.0, 1.0, 0.3, 0.0);
            Packing = new RandomPack(rows, volumeFraction, fiberParameters);

            for (string[] parts = nextLine(); parts[0] != "*END"; parts = nextLine())
            {
                if (!CheckForMeshingOptions(parts))
                    RandomPack.ReadAndSetRandomPackingOptions(parts, Packing);
            }

            return (radius, repetitions);
        }

        internal RandomRVEGenerationOptions ReadOptions(Func<string[]> nextLine)
        {
            var (radius, repetitions) = ReadPackingSettings(nextLine);
            var fibers = Packing.FiberParams as FiberMultipleRadiiParameters;
            return new RandomRVEGenerationOptions
            {
                FiberRadius = radius,
                FiberVolumeFraction = Packing.FVolFraction,
                NRows = Packing.NRows,
                NRepetitions = repetitions,
                MultipleRadii = fibers?.CopyRadii(),
                MultipleRadiiPercentages = fibers?.CopyPercentages(),
                MinSpacingBetweenFibers = Packing.minSpacingBetweenFibers,
                NFibersPerSquare = Packing.nFibersPerSquare,
                SquareMargin = Packing.squareMargin,
                RVEHOverW = Packing.RVEHOverW,
                RVEThickness = Packing.RVEThickness,
                ContactDampingCoeff = Packing.contactDampingCoeff,
                GlobalDampingCoeff = Packing.globalDampingCoeff,
                IncreasingDampingCoeff = Packing.increasingDampingCoeff,
                PerKETol = Packing.perKETol,
                NMaxSteps = Packing.nMaxSteps,
                NUndampedSteps = Packing.nUndampedSteps,
                IsNRowsActuallyNFibers = Packing.isNRowsActuallyNFibers,
                DoNotAllowOverlaps = Packing.doNotAllowOverlaps,
                MinSpacingBetweenFiberAndSolidBoundary = Packing.minSpacingBetweenFiberAndSolidBoundary,
                SolidBoundaryY = Packing.BoundaryTypes[1] == BoundaryType.Solid,
                SolidBoundaryZ = Packing.BoundaryTypes[2] == BoundaryType.Solid
            };
        }

        internal RandomRVEFileOptions ReadFileOptions() => new()
        {
            SaveResults = Packing.saveResults,
            SaveFinalPositions = Packing.saveFinalPositions,
            SaveFinalPositionsWithoutProjections = Packing.saveFinalPositionsWithoutProjections,
            SaveVfStatistics = Packing.saveVfStatistics,
            SaveConnectionPlot = Packing.saveConnectionPlot,
            MeshFamily = createFxTMesh ? elConfig : null,
            CrossPlyThickness = isCrossPly ? crossPlyThickness : null
        };

		private bool CheckForMeshingOptions(string[] sInputs)
		{
			bool wasMeshingOption = false;

            if (sInputs[0] == "FxTMesh")
            {
                createFxTMesh = true;
                FxTElementFamily elementFamily = (FxTElementFamily)int.Parse(sInputs[1]);
				elConfig = elementFamily;
                wasMeshingOption = true;

            }
			else if (sInputs[0] == "CrossPly")
            {
                isCrossPly = true;
                crossPlyThickness = Convert.ToDouble(sInputs[1]);
				wasMeshingOption = true;
            }
			return wasMeshingOption;
        }

		#endregion
	}
}