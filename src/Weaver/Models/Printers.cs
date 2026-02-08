namespace Weaver.Models;

using System;

public record Printer(
    string DisplayName,
    PrinterModel Model,
    BedSize PrintableBed,
    RealBedBounds RealBed,
    string PrintFinishedMarker,
    double MaxBedTemp,
    double MaxNozzleTemp,
    bool HasAMS
)
{
    public Predicate<string> PrintFinishedPredicate =>
        line => string.Equals(line.Trim(), PrintFinishedMarker.Trim(), StringComparison.Ordinal);
}

public record BedSize(
    double Width,
    double Length,
    double Height
)
{
    public bool Contains(double? x, double? y, double? z)
    {
        if (x.HasValue && (x.Value < 0 || x.Value > Width))
            return false;
        if (y.HasValue && (y.Value < 0 || y.Value > Length))
            return false;
        if (z.HasValue && (z.Value < 0 || z.Value > Height))
            return false;
        return true;
    }

    public (double Min, double Max) GetXBounds() => (0, Width);
    public (double Min, double Max) GetYBounds() => (0, Length);
    public (double Min, double Max) GetZBounds() => (0, Height);
}

public record RealBedBounds(
    double MinX,
    double MaxX,
    double MinY,
    double MaxY,
    double MinZ,
    double MaxZ
)
{
    public bool Contains(double? x, double? y, double? z)
    {
        if (x.HasValue && (x.Value < MinX || x.Value > MaxX))
            return false;
        if (y.HasValue && (y.Value < MinY || y.Value > MaxY))
            return false;
        if (z.HasValue && (z.Value < MinZ || z.Value > MaxZ))
            return false;
        return true;
    }
}

public enum PrinterModel
{
    Unknown,
    A1,
    A1M,
}

// ---------- Static printer definitions ----------
public static class Printers
{
    public static readonly Printer A1 = new(
        "Bambu Lab A1",
        PrinterModel.A1,
        PrintableBed: new BedSize(256, 256, 256),
        // Real machine envelope for validation of non-print travel and routines.
        RealBed: new RealBedBounds(
            MinX: -20, MaxX: 276,
            MinY: -20, MaxY: 276,
            MinZ: -5,  MaxZ: 276
        ),
        PrintFinishedMarker: ";=====printer finish  sound=========",
        MaxBedTemp: 100,
        MaxNozzleTemp: 300,
        HasAMS: false
    );

    public static readonly Printer A1M = new(
        "Bambu Lab A1 Mini",
        PrinterModel.A1M,
        PrintableBed: new BedSize(180, 180, 180),
        RealBed: new RealBedBounds(
            MinX: -30, MaxX: 195,
            MinY: -20, MaxY: 195,
            MinZ: -5,  MaxZ: 185
        ),
        PrintFinishedMarker: ";=====printer finish  sound=========",
        MaxBedTemp: 100,
        MaxNozzleTemp: 300,
        HasAMS: false
    );
}
