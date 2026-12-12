using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;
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
        Assert.Equal("Metadata/plate_1.gcode", job.SourceGCodePath);
    }

    [Fact]
    public void CompileMultiJob_ReplacesPlateGCodeAndMd5_AndKeepsOtherEntries()
    {
        var compiler = new ThreeMFCompiler();
        var template = TestData.Build3MfArchive(TestData.BuildValidGCode(), "persist");
        var compiledGCode = TestData.BuildValidGCode(plateSuffix: "compiled_plate")
            + "\n; compiled by test\n";

        var output = compiler.CompileMultiJob(compiledGCode, template, "Metadata/plate_1.gcode");

        var writtenGCode = TestData.ReadTextEntry(output, "Metadata/plate_1.gcode");
        var writtenMd5 = TestData.ReadTextEntry(output, "Metadata/plate_1.gcode.md5");
        var retainedEntry = TestData.ReadTextEntry(output, "Metadata/keep.txt");

        Assert.Equal(compiledGCode, writtenGCode);
        Assert.Equal(TestData.ComputeMd5(compiledGCode), writtenMd5, ignoreCase: true);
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

        var output3Mf = threeMfCompiler.CompileMultiJob(compileResult.Output, job.Source3MFFile!, job.SourceGCodePath!);
        var outputGCode = TestData.ReadTextEntry(output3Mf, "Metadata/plate_1.gcode");
        var retainedEntry = TestData.ReadTextEntry(output3Mf, "Metadata/keep.txt");

        Assert.Contains("; WEAVER: Total Jobs: 1", outputGCode);
        Assert.Contains("plate_round_trip", outputGCode);
        Assert.Equal("keep-me", retainedEntry);
    }

    [Fact]
    public async Task ExportTwoCopies_ReplacesTheReferencedPlateAndHashesTheStoredBytes()
    {
        const string platePath = "Metadata/plate_3.gcode";
        const string relationshipsPath = "Metadata/_rels/model_settings.config.rels";
        const string modelSettingsPath = "Metadata/model_settings.config";
        const string relationships = """
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Target="/Metadata/plate_3.gcode" Id="rel-1" Type="http://schemas.bambulab.com/package/2021/gcode"/>
            </Relationships>
            """;
        const string modelSettings = """
            <config><plate>
              <metadata key="plater_id" value="3"/>
              <metadata key="gcode_file" value="Metadata/plate_3.gcode"/>
            </plate></config>
            """;
        using var template = new MemoryStream();
        using (var zip = new ZipArchive(template, ZipArchiveMode.Create, leaveOpen: true))
        {
            TestData.WriteText(zip, platePath, TestData.BuildValidGCode());
            TestData.WriteText(zip, platePath + ".md5", "oldhash");
            TestData.WriteText(zip, relationshipsPath, relationships);
            TestData.WriteText(zip, modelSettingsPath, modelSettings);
        }

        var extractor = new ThreeMFExtractor(new GCodeParser());
        template.Position = 0;
        var first = Assert.Single((await extractor.ExtractJobs(template)).Jobs);
        template.Position = 0;
        var second = Assert.Single((await extractor.ExtractJobs(template)).Jobs);
        Assert.Equal(platePath, first.SourceGCodePath);

        var routine = PlateChangeRoutines.A1M_MOD_APC;
        var result = new GCodeCompiler(new AppSettings()).Compile(new[] { first, second }, first.Printer, routine);
        Assert.False(result.HasErrors);
        var output = new ThreeMFCompiler().CompileMultiJob(result.Output, first.Source3MFFile!, first.SourceGCodePath!);

        var actualRelationships = TestData.ReadTextEntry(output, relationshipsPath);
        var relationship = Assert.Single(XDocument.Parse(actualRelationships).Root!.Elements());
        var target = relationship.Attribute("Target")!.Value.TrimStart('/');
        Assert.Equal(platePath, target);
        Assert.Equal(modelSettings, TestData.ReadTextEntry(output, modelSettingsPath));
        using var archive = new ZipArchive(new MemoryStream(output));
        Assert.Equal(target, Assert.Single(archive.Entries, entry => entry.Name.EndsWith(".gcode")).FullName);
        using var gcodeStream = archive.GetEntry(target)!.Open();
        using var gcodeBytes = new MemoryStream();
        gcodeStream.CopyTo(gcodeBytes);
        var storedGCode = gcodeBytes.ToArray();
        Assert.Equal(Encoding.UTF8.GetBytes(result.Output), storedGCode);
        using var checksumStream = archive.GetEntry(target + ".md5")!.Open();
        using var checksumBytes = new MemoryStream();
        checksumStream.CopyTo(checksumBytes);
        Assert.Equal(Encoding.ASCII.GetBytes(Convert.ToHexString(MD5.HashData(storedGCode))), checksumBytes.ToArray());

        var routineText = routine.GCode.ToContentString();
        var firstJob = result.Output.IndexOf("; WEAVER: Start of Job 1/2", StringComparison.Ordinal);
        var plateChange = result.Output.IndexOf(routineText, StringComparison.Ordinal);
        var secondJob = result.Output.IndexOf("; WEAVER: Start of Job 2/2", StringComparison.Ordinal);
        Assert.True(firstJob >= 0 && firstJob < plateChange && plateChange < secondJob);
        Assert.Equal(plateChange, result.Output.LastIndexOf(routineText, StringComparison.Ordinal));
    }
}
