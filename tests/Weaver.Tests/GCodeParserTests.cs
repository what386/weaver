using System;
using Xunit;
using Weaver.Models;
using Weaver.Services;

namespace Weaver.Tests;

public sealed class GCodeParserTests
{
    [Fact]
    public void ValidateGCodeFile_ReturnsFalse_WhenRequiredHeadersAreMissing()
    {
        var parser = new GCodeParser();

        var isValid = parser.ValidateGCodeFile("G1 X10 Y10\nM104 S210\n");

        Assert.False(isValid);
    }

    [Fact]
    public void ParseGCodeFile_ExtractsExpectedMetadata()
    {
        var parser = new GCodeParser();
        var gcode = TestData.BuildValidGCode();

        var result = parser.ParseGCodeFile(gcode, "plate_42.gcode");

        Assert.False(result.HasErrors);
        Assert.Equal("plate_42", result.Metadata.PlateName);
        Assert.Equal(new TimeSpan(1, 2, 3), result.Metadata.PrintTime);
        Assert.Equal(PrinterModel.A1M, result.Metadata.PrinterModel);
        Assert.Equal(2, result.Metadata.Filaments.Length);
        Assert.Equal(FilamentKind.PLA, result.Metadata.Filaments[0].FilamentKind);
        Assert.Equal(FilamentKind.PETG, result.Metadata.Filaments[1].FilamentKind);
        Assert.Equal(10.5, result.Metadata.Filaments[0].WeightGrams, 3);
        Assert.Equal(20.25, result.Metadata.Filaments[1].WeightGrams, 3);
    }
}
