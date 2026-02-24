using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using Weaver.Models;
using Weaver.Services;

namespace Weaver.Tests;

public sealed class GCodeCompilerTests
{
    [Fact]
    public void Compile_WithTwoJobs_InsertsPlateChangeBetweenJobs_AndReportsPerJobProgress()
    {
        var compiler = new GCodeCompiler(new AppSettings());
        var jobs = new[]
        {
            TestData.CreateJob("plate_a"),
            TestData.CreateJob("plate_b")
        };

        var routine = new PlateChangeRoutine(
            Name: "Test Routine",
            Description: "Injected for test",
            Model: PrinterModel.A1M,
            GCode: new GCodeRoutine(new[] { ";SWAP_STEP" }));

        var progress = new List<CompileProgress>();

        var result = compiler.Compile(jobs, Printers.A1M, routine, p => progress.Add(p));

        Assert.False(result.HasErrors);
        Assert.Equal(4, progress.Count);

        Assert.Equal((1, "Validating", 0d), (progress[0].JobIndex, progress[0].Stage, progress[0].PercentComplete));
        Assert.Equal((1, "Compiled", 100d), (progress[1].JobIndex, progress[1].Stage, progress[1].PercentComplete));
        Assert.Equal((2, "Validating", 0d), (progress[2].JobIndex, progress[2].Stage, progress[2].PercentComplete));
        Assert.Equal((2, "Compiled", 100d), (progress[3].JobIndex, progress[3].Stage, progress[3].PercentComplete));

        Assert.Equal(1, result.Output.Split(";SWAP_STEP", StringSplitOptions.None).Length - 1);
    }

    [Fact]
    public void Compile_DoesNotWarn_ForMovesOutsidePrintableButInsideRealBed()
    {
        var compiler = new GCodeCompiler(new AppSettings());
        var jobs = new[]
        {
            TestData.CreateJob("plate_real_bounds", moveLine: "G1 X-10 Y10 Z0.2 E1 F1200")
        };

        var result = compiler.Compile(jobs, Printers.A1M, routine: null);

        Assert.False(result.HasErrors);
        Assert.DoesNotContain(result.Diagnostics, d => d.Message.Contains("outside", StringComparison.OrdinalIgnoreCase));
    }
}
