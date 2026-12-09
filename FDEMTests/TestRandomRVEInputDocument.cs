using System;
using System.Globalization;
using System.IO;
using System.Linq;
using FDEMCore;
using FDEMCore.FxTMesh.Meshing;
using NUnit.Framework;

namespace FDEMTests
{
    public class TestRandomRVEInputDocument
    {
        [Test]
        public void RoundTripPreservesHiddenOptionsAndEditsTheEffectiveValue()
        {
            WithTempDirectory(dir =>
            {
                string path = Path.Combine(dir, "original.txt");
                string edited = Path.Combine(dir, "edited.txt");
                string text = string.Join("\r\n", new[]
                {
                    "** Input settings", "", "r\t1.75\t\tradius", "Vf\t0.500000000000014",
                    "nRows\t3", "nRep\t2", "", "FPerSquare\t1", "FPerSquare\t2\t\tactive",
                    "MultipleRadii\t1/2, 60/40,", "ConDamp\t1.7", "RVEThickness\t7.5",
                    "SaveResults\tTrue", "SaveFinalPositionsWithoutProjections\tTrue",
                    "FxTMesh\t2", "CrossPly\t0.035", "*END", ""
                });
                File.WriteAllText(path, text);
                var document = RandomRVEInputDocument.Load(path);
                var options = document.CreateOptions();

                Assert.That(options.NRows, Is.EqualTo(3));
                Assert.That(options.IsNRowsActuallyNFibers, Is.False);
                Assert.That(options.NRepetitions, Is.EqualTo(2));
                Assert.That(options.MultipleRadii, Is.EqualTo(new[] { 1d, 2d }));
                Assert.That(options.MultipleRadiiPercentages, Is.EqualTo(new[] { 60d, 40d }));
                Assert.That(options.ContactDampingCoeff, Is.EqualTo(1.7));
                Assert.That(options.RVEThickness, Is.EqualTo(7.5));

                document.Save(edited, options);
                Assert.That(File.ReadAllText(edited), Is.EqualTo(text));

                options.NFibersPerSquare = 4;
                options.SolidBoundaryZ = true;
                document.Save(edited, options);
                string expected = text.Replace("FPerSquare\t2\t\tactive", "FPerSquare\t4\t\tactive")
                    .Replace("*END", "BoundaryTypes\tp/s\r\n*END");
                Assert.That(File.ReadAllText(edited), Is.EqualTo(expected));

                var reloaded = RandomRVEInputDocument.Load(edited).CreateOptions();
                Assert.That(reloaded.NFibersPerSquare, Is.EqualTo(4));
                Assert.That(reloaded.SolidBoundaryZ, Is.True);
                Assert.That(reloaded.FiberVolumeFraction, Is.EqualTo(options.FiberVolumeFraction));
            });
        }

        [Test]
        public void EditsAndDisablesRadiusMixturesWithoutLosingOtherOptions()
        {
            WithTempDirectory(dir =>
            {
                string source = Path.Combine(dir, "legacy.txt");
                string saved = Path.Combine(dir, "advanced.txt");
                File.WriteAllLines(source, new[]
                {
                    "r\t1", "Vf\t0.35", "nRows\t3", "nRep\t2",
                    "MultipleRadii\t1/2, 50/50,",
                    "MultipleRadii\t1/3, 60/40,\t\teffective",
                    "ConDamp\t0.2", "SaveFinalPositions\tTrue", "FxTMesh\t2", "*END"
                });

                var document = RandomRVEInputDocument.Load(source);
                var options = document.CreateOptions();
                options.MultipleRadii = new[] { 1.2, 2.4 };
                options.MultipleRadiiPercentages = new[] { 59.8, 40.0 };
                options.MinSpacingBetweenFiberAndSolidBoundary = 0.015;
                options.ContactDampingCoeff = 0.8;
                options.GlobalDampingCoeff = 0.45;
                options.IncreasingDampingCoeff = 0.002;
                options.NMaxSteps = 650;
                options.NUndampedSteps = 75;
                document.Save(saved, options);

                var reloaded = RandomRVEInputDocument.Load(saved).CreateOptions();
                Assert.That(reloaded.MultipleRadii, Is.EqualTo(new[] { 1.2, 2.4 }));
                Assert.That(reloaded.MultipleRadiiPercentages, Is.EqualTo(new[] { 59.8, 40.0 }));
                Assert.That(reloaded.MinSpacingBetweenFiberAndSolidBoundary, Is.EqualTo(0.015));
                Assert.That(reloaded.ContactDampingCoeff, Is.EqualTo(0.8));
                Assert.That(reloaded.GlobalDampingCoeff, Is.EqualTo(0.45));
                Assert.That(reloaded.IncreasingDampingCoeff, Is.EqualTo(0.002));
                Assert.That(reloaded.NMaxSteps, Is.EqualTo(650));
                Assert.That(reloaded.NUndampedSteps, Is.EqualTo(75));

                string[] lines = File.ReadAllLines(saved);
                Assert.That(lines, Does.Contain("MultipleRadii\t1/2, 50/50,"));
                Assert.That(lines, Does.Contain("MultipleRadii\t1.2/2.4, 59.8/40\t\teffective"));
                Assert.That(lines, Does.Contain("FxTMesh\t2"));
                Assert.That(lines, Does.Contain("SaveFinalPositions\tTrue"));

                options.MultipleRadii = null;
                options.MultipleRadiiPercentages = null;
                document.Save(saved, options);
                Assert.That(RandomRVEInputDocument.Load(saved).CreateOptions().MultipleRadii, Is.Null);
                lines = File.ReadAllLines(saved);
                Assert.That(lines.Any(line => line.StartsWith("MultipleRadii\t")), Is.False);
                Assert.That(lines, Does.Contain("** MultipleRadii\t1/2, 50/50,"));
                Assert.That(lines, Does.Contain("FxTMesh\t2"));
            });
        }

        [Test]
        public void BatchOptionsRoundTripAndCanBeEditedOrDisabled()
        {
            WithTempDirectory(dir =>
            {
                string source = Path.Combine(dir, "batch.txt");
                string saved = Path.Combine(dir, "saved.txt");
                string original = string.Join(Environment.NewLine, new[]
                {
                    "r\t1", "Vf\t0.4", "nRows\t3", "nRep\t2", "RVEThickness\t5.5",
                    "perKECutoff\t0.005", "SaveResults\tTrue", "SaveFinalPositions\tTrue",
                    "SaveFinalPositionsWithoutProjections\tTrue", "SaveVfStatistics\tFalse",
                    "SaveConnectionPlot\tTrue", "FxTMesh\t2", "FxTMesh\t22", "CrossPly\t0.035",
                    "** Keep this comment", "*END", ""
                });
                File.WriteAllText(source, original);
                var document = RandomRVEInputDocument.Load(source);
                var generation = document.CreateOptions();
                var batch = document.CreateFileOptions();
                Assert.That(batch.SaveFinalPositions && batch.SaveFinalPositionsWithoutProjections, Is.True);
                Assert.That(batch.SaveConnectionPlot, Is.True);
                Assert.That(batch.MeshFamily, Is.EqualTo(FxTElementFamily.Type2_2p5));
                Assert.That(batch.CrossPlyThickness, Is.EqualTo(0.035));
                document.Save(saved, generation, batch);
                Assert.That(File.ReadAllText(saved), Is.EqualTo(original));

                generation.NRepetitions = 4;
                generation.IsNRowsActuallyNFibers = true;
                generation.RVEThickness = 7.5;
                generation.PerKETol = 0.008;
                batch.SaveResults = false;
                batch.SaveFinalPositions = false;
                batch.SaveVfStatistics = true;
                batch.MeshFamily = FxTElementFamily.Type3;
                batch.CrossPlyThickness = 0.06;
                document.Save(saved, generation, batch);

                var updated = RandomRVEInputDocument.Load(saved);
                Assert.That(updated.CreateFileOptions(), Is.EqualTo(batch));
                var settings = updated.CreateOptions();
                Assert.That(settings.NRepetitions, Is.EqualTo(4));
                Assert.That(settings.IsNRowsActuallyNFibers, Is.True);
                Assert.That(settings.RVEThickness, Is.EqualTo(7.5));
                Assert.That(settings.PerKETol, Is.EqualTo(0.008));

                batch.MeshFamily = null;
                batch.CrossPlyThickness = null;
                document.Save(saved, generation, batch);
                Assert.That(RandomRVEInputDocument.Load(saved).CreateFileOptions(), Is.EqualTo(batch));
                Assert.That(File.ReadAllLines(saved), Does.Contain("** FxTMesh\t2"));
                Assert.That(File.ReadAllLines(saved), Does.Contain("** Keep this comment"));
            });
        }

        [Test]
        public void NewInputFileCanRunThroughTheExistingBatchEntryPoint()
        {
            WithTempDirectory(dir =>
            {
                string path = Path.Combine(dir, "generator-input.txt");
                var settings = new RandomRVEGenerationOptions
                {
                    FiberRadius = 1,
                    FiberVolumeFraction = 0.35,
                    NRows = 14,
                    IsNRowsActuallyNFibers = true,
                    NFibersPerSquare = 3,
                    NMaxSteps = 500,
                    NUndampedSteps = 100
                };
                CultureInfo prior = CultureInfo.CurrentCulture;
                try
                {
                    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                    RandomRVEInputDocument.Create().Save(path, settings);
                    var imported = RandomRVEInputDocument.Load(path).CreateOptions();
                    Assert.That(imported.FiberVolumeFraction, Is.EqualTo(0.35));
                    Assert.That(CultureInfo.CurrentCulture.Name, Is.EqualTo("fr-FR"));

                    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
                    var batch = new RandomRVEGeneratorInputFile(Path.GetFileName(path), dir);
                    batch.Initiate();
                    Assert.That(batch.Packing.LFibers.Count, Is.EqualTo(14));
                    Assert.That(Directory.EnumerateFiles(dir, "*_Pack*.csv").Any(), Is.True);
                }
                finally
                {
                    CultureInfo.CurrentCulture = prior;
                }
            });
        }

        private static void WithTempDirectory(Action<string> action)
        {
            DirectoryInfo directory = Directory.CreateTempSubdirectory("FiberDEMInput-");
            try
            {
                action(directory.FullName);
            }
            finally
            {
                foreach (FileInfo file in directory.EnumerateFiles())
                    file.Delete();
                directory.Delete();
            }
        }
    }
}
