namespace Weaver.Models;

using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

public record ThreeMFJob(
    string PlateName,
    Filament[] Filaments,
    GCodeRoutine EmbeddedGCode,
    Printer Printer,
    PlateChangeRoutine? Routine,
    TimeSpan PrintTime,
    string? ModelImage,
    byte[]? Source3MFFile  // The original 3MF file bytes (null for standalone .gcode)
) : INotifyPropertyChanged
{
    public string? SourceGCodePath { get; init; }

    private bool _isSelected = true;
    private bool _isProcessing;
    private string _progressStage = "Ready";
    private string _progressDetail = string.Empty;
    private double _progressPercent;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected != value)
            {
                _isSelected = value;
                OnPropertyChanged();
            }
        }
    }

    public bool IsProcessing
    {
        get => _isProcessing;
        set
        {
            if (_isProcessing != value)
            {
                _isProcessing = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasProgressInfo));
            }
        }
    }

    public string ProgressStage
    {
        get => _progressStage;
        set
        {
            if (_progressStage != value)
            {
                _progressStage = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ProgressLine));
                OnPropertyChanged(nameof(HasProgressInfo));
            }
        }
    }

    public string ProgressDetail
    {
        get => _progressDetail;
        set
        {
            if (_progressDetail != value)
            {
                _progressDetail = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ProgressLine));
                OnPropertyChanged(nameof(HasProgressInfo));
            }
        }
    }

    public double ProgressPercent
    {
        get => _progressPercent;
        set
        {
            var clamped = value switch
            {
                < 0 => 0,
                > 100 => 100,
                _ => value,
            };

            if (Math.Abs(_progressPercent - clamped) > 0.001)
            {
                _progressPercent = clamped;
                OnPropertyChanged();
            }
        }
    }

    public string ProgressLine =>
        string.IsNullOrWhiteSpace(ProgressDetail)
            ? ProgressStage
            : $"{ProgressStage} - {ProgressDetail}";

    public bool HasProgressInfo =>
        IsProcessing || !string.IsNullOrWhiteSpace(ProgressDetail) || !string.Equals(ProgressStage, "Ready", StringComparison.Ordinal);

    public event PropertyChangedEventHandler? PropertyChanged;

    protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
