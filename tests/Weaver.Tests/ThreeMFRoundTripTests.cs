using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using Weaver.Models;
using Weaver.Services;

namespace Weaver.Tests;

public sealed class ThreeMFRoundTripTests
{
    [Fact]
    public async Task ExtractJobs_ReadsSyntheticArchive_AndStoresOriginal3MfBytes()
    {
        var parser = new GCodeParser();
        var extractor = new ThreeMFExtractor(parser);
        var expectedGCode = TestData.BuildValidGCode(plateSuffix: "plate_1");
        var archiveBytes = TestData.Build3MfArchive(expectedGCode, "keep");

        using var stream = new MemoryStream(archiveBytes);
        var result = await extractor.ExtractJobs(stream);

        Assert.True(result.IsSuccess);
        var job = Assert.Single(result.Jobs);
        Assert.Equal("plate_1", job.PlateName);
        Assert.Equal(PrinterModel.A1M, job.Printer.Model);
        Assert.NotNull(job.Source3MFFile);
        Assert.True(archiveBytes.SequenceEqual(job.Source3MFFile!));
    }

    [Fact]
    public void CompileMultiJob_ReplacesPlateGCodeAndMd5_AndKeepsOtherEntries()
    {
        var compiler = new ThreeMFCompiler();
        var template = TestData.Build3MfArchive(TestData.BuildValidGCode(), "persist");
        var compiledGCode = TestData.BuildValidGCode(plateSuffix: "compiled_plate")
            + "\n; compiled by test\n";

        var output = compiler.CompileMultiJob(compiledGCode, template);

        var writtenGCode = TestData.ReadTextEntry(output, "Metadata/plate_1.gcode");
        var writtenMd5 = TestData.ReadTextEntry(output, "Metadata/plate_1.gcode.md5");
        var retainedEntry = TestData.ReadTextEntry(output, "Metadata/keep.txt");

        Assert.Equal(compiledGCode, writtenGCode);
        Assert.Equal(TestData.ComputeMd5(compiledGCode), writtenMd5);
        Assert.Equal("persist", retainedEntry);
    }

    [Fact]
    public async Task ExtractCompileAndExport_RoundTripsThrough3MfAndInjectsCompiledOutput()
    {
        var parser = new GCodeParser();
        var extractor = new ThreeMFExtractor(parser);
        var gcodeCompiler = new GCodeCompiler(new AppSettings());
        var threeMfCompiler = new ThreeMFCompiler();
        var sourceGCode = TestData.BuildValidGCode(plateSuffix: "plate_round_trip");
        var source3Mf = TestData.Build3MfArchive(sourceGCode, "keep-me");

        using var stream = new MemoryStream(source3Mf);
        var extractionResult = await extractor.ExtractJobs(stream);
        var job = Assert.Single(extractionResult.Jobs);

        var compileResult = gcodeCompiler.Compile(new[] { job }, job.Printer, routine: null);
        Assert.False(compileResult.HasErrors);

        var output3Mf = threeMfCompiler.CompileMultiJob(compileResult.Output, job.Source3MFFile!);
        var outputGCode = TestData.ReadTextEntry(output3Mf, "Metadata/plate_1.gcode");
        var retainedEntry = TestData.ReadTextEntry(output3Mf, "Metadata/keep.txt");

        Assert.Contains("; WEAVER: Total Jobs: 1", outputGCode);
        Assert.Contains("plate_round_trip", outputGCode);
        Assert.Equal("keep-me", retainedEntry);
    }
}
