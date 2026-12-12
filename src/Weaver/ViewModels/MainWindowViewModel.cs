using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Weaver.Models;
using Weaver.Services;

namespace Weaver.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    private readonly IFileService _fileService;
    private readonly GCodeCompiler _compiler;
    private readonly ThreeMFCompiler _threeMFCompiler;
    private string? _compiledGCode;
    private (byte[] Archive, string GCodePath)? _compiledTemplate3MF;
    private string? _compiledSuggestedFileName;
    private IReadOnlyList<ThreeMFJob> _compiledJobs = Array.Empty<ThreeMFJob>();

    [ObservableProperty]
    private ObservableCollection<ThreeMFJob> _jobs = new();

    [ObservableProperty]
    private ObservableCollection<string> _logs = new();

    [ObservableProperty]
    private Printer _selectedPrinter;

    [ObservableProperty]
    private PlateChangeRoutine? _selectedPlateChangeRoutine;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private bool _isDragOver;

    [ObservableProperty]
    private string _statusMessage = "Ready";

    public ObservableCollection<Printer> AvailablePrinters { get; }
    public ObservableCollection<PlateChangeRoutine> AvailablePlateChangeRoutines { get; }

    public TimeSpan TotalPrintTime =>
        TimeSpan.FromSeconds(Jobs.Where(j => j.IsSelected).Sum(j => j.PrintTime.TotalSeconds));

    public int SelectedJobCount => Jobs.Count(j => j.IsSelected);

    public bool HasJobs => Jobs.Count > 0;
    public bool HasLogs => Logs.Count > 0;
    public bool HasSelectedTemplate => Jobs.Any(j => j.IsSelected && j.Source3MFFile != null);
    public bool HasCompiledOutput => !string.IsNullOrWhiteSpace(_compiledGCode) && _compiledTemplate3MF != null;

    public string CompileJobsToolTip =>
        IsBusy ? "Please wait for the current operation to finish"
        : SelectedJobCount == 0 ? "Select at least one job to compile"
        : !HasSelectedTemplate ? "Select at least one 3MF job as template"
        : "Compile selected jobs";

    public string Export3MFToolTip =>
        IsBusy ? "Please wait for the current operation to finish"
        : !HasCompiledOutput ? "Compile jobs before exporting"
        : "Export compiled output as 3MF";

    public MainWindowViewModel()
    {
        _fileService = GetService<IFileService>();
        _compiler = GetService<GCodeCompiler>();
        _threeMFCompiler = GetService<ThreeMFCompiler>();

        // Initialize available printers
        AvailablePrinters = new ObservableCollection<Printer>
        {
            Printers.A1M,
            Printers.A1,
        };

        // Initialize plate change routines
        AvailablePlateChangeRoutines = new ObservableCollection<PlateChangeRoutine>
        {
            PlateChangeRoutines.A1M_MOD_APC,
            PlateChangeRoutines.A1M_APC,
            PlateChangeRoutines.A1M_SwapMod,
        };

        // Set defaults
        _selectedPrinter = AvailablePrinters[0];
        _selectedPlateChangeRoutine = AvailablePlateChangeRoutines[0];

        Jobs.CollectionChanged += OnJobsCollectionChanged;
    }

    partial void OnIsBusyChanged(bool value)
    {
        CompileJobsCommand.NotifyCanExecuteChanged();
        ExportCompiled3MFCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CompileJobsToolTip));
        OnPropertyChanged(nameof(Export3MFToolTip));
    }

    partial void OnSelectedPrinterChanged(Printer value) => InvalidateCompiledOutput();

    partial void OnSelectedPlateChangeRoutineChanged(PlateChangeRoutine? value) => InvalidateCompiledOutput();

    partial void OnIsDragOverChanged(bool value)
    {
        if (value)
        {
            StatusMessage = "Drop files to load";
        }
        else if (!IsBusy && StatusMessage == "Drop files to load")
        {
            StatusMessage = HasJobs ? $"Loaded {Jobs.Count} jobs" : "Ready";
        }
    }

    [RelayCommand]
    private async Task LoadFiles()
    {
        try
        {
            InvalidateCompiledOutput();
            IsBusy = true;
            StatusMessage = "Loading files...";
            var progressDetail = string.Empty;

            var topLevel = App.Current?.ApplicationLifetime is
                Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop
                ? desktop.MainWindow
                : null;

            if (topLevel == null)
            {
                AddLog("✗ Could not get main window reference");
                return;
            }

            var result = await _fileService.LoadFilesAsync(topLevel, p =>
            {
                progressDetail = $"File {p.ProcessedFiles}/{p.TotalFiles}";
                Dispatcher.UIThread.Post(() =>
                {
                    StatusMessage = $"{p.Stage}: {p.FileName} ({progressDetail})";
                });
            });

            if (result == null)
            {
                StatusMessage = "File loading cancelled";
                return;
            }

            foreach (var job in result.Jobs)
            {
                if (!string.IsNullOrWhiteSpace(progressDetail))
                {
                    job.ProgressStage = "Loaded";
                    job.ProgressDetail = progressDetail;
                    job.ProgressPercent = 100;
                }
                Jobs.Add(job);
            }

            LogDiagnostics(result);

            if (result.Jobs.Length > 0)
            {
                AddLog($"✓ Loaded {result.Jobs.Length} job(s)");
                StatusMessage = result.HasErrors
                    ? $"Loaded {result.Jobs.Length} jobs with issues"
                    : $"Loaded {result.Jobs.Length} jobs";
            }
            else
            {
                AddLog("✗ Failed to load files");
                StatusMessage = "Failed to load files";
            }
        }
        catch (Exception ex)
        {
            AddLog($"✗ Error: {ex.Message}");
            StatusMessage = "Error loading files";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanCompileJobs() => !IsBusy && SelectedJobCount > 0 && HasSelectedTemplate;
    private bool CanExportCompiled3MF() => !IsBusy && HasCompiledOutput;

    [RelayCommand(CanExecute = nameof(CanCompileJobs))]
    private async Task CompileJobs()
    {
        var selectedJobs = Jobs.Where(j => j.IsSelected).ToList();

        if (selectedJobs.Count == 0)
        {
            AddLog("⚠ No jobs selected for compilation");
            return;
        }

        var templateJob = selectedJobs.FirstOrDefault(j => j.Source3MFFile != null);
        if (templateJob?.Source3MFFile == null || templateJob.SourceGCodePath == null)
        {
            AddLog("✗ At least one selected job must come from a 3MF file");
            AddLog("  A selected 3MF is required as the output template");
            return;
        }

        if (SelectedPlateChangeRoutine == null)
        {
            AddLog("⚠ No plate change routine selected");
            return;
        }

        try
        {
            InvalidateCompiledOutput();
            IsBusy = true;
            StatusMessage = "Compiling jobs...";
            PrepareJobsForProcessing(selectedJobs);

            AddLog($"Compiling {selectedJobs.Count} selected job(s)...");

            // Compile G-code
            var result = await Task.Run(() =>
                _compiler.Compile(
                    selectedJobs,
                    SelectedPrinter,
                    SelectedPlateChangeRoutine,
                    progress =>
                    {
                        Dispatcher.UIThread.Post(() =>
                        {
                            UpdateCompileProgress(selectedJobs, progress);
                        });
                    })
            );

            if (result.HasErrors)
            {
                AddLog("✗ Compilation failed with errors:");
                foreach (var error in result.Errors)
                    AddLog($"  ✗ {error}");
                StatusMessage = "Compilation failed";
                return;
            }

            if (result.HasWarnings)
            {
                AddLog("⚠ Compilation succeeded with warnings:");
                foreach (var warning in result.Warnings)
                    AddLog($"  ⚠ {warning}");
            }

            _compiledGCode = result.Output;
            _compiledTemplate3MF = (templateJob.Source3MFFile.ToArray(), templateJob.SourceGCodePath);
            _compiledSuggestedFileName = selectedJobs.Count == 1
                ? $"{selectedJobs[0].PlateName}_compiled.gcode.3mf"
                : $"multi_job_{selectedJobs.Count}plates_{DateTime.Now:yyyyMMdd_HHmmss}.gcode.3mf";
            _compiledJobs = selectedJobs.ToArray();
            OnPropertyChanged(nameof(HasCompiledOutput));
            OnPropertyChanged(nameof(Export3MFToolTip));
            ExportCompiled3MFCommand.NotifyCanExecuteChanged();

            foreach (var job in selectedJobs)
            {
                job.IsProcessing = false;
            }

            AddLog($"✓ Compilation successful! Total time: {result.TotalPrintTime:hh\\:mm\\:ss}");
            AddLog("✓ Output ready. Use 'Export 3MF' to save.");
            StatusMessage = "Compilation complete. Ready to export.";
        }
        catch (Exception ex)
        {
            AddLog($"✗ Error: {ex.Message}");
            StatusMessage = "Compilation error";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanExportCompiled3MF))]
    private async Task ExportCompiled3MF()
    {
        if (!HasCompiledOutput || _compiledTemplate3MF is not { } template || _compiledGCode == null)
            return;

        try
        {
            IsBusy = true;
            StatusMessage = "Exporting compiled 3MF...";

            if (_compiledJobs.Count > 0)
            {
                MarkJobsStage(
                    _compiledJobs,
                    stage: "Packaging 3MF",
                    detail: $"Job {_compiledJobs.Count}/{_compiledJobs.Count}",
                    percent: 100,
                    isProcessing: true);
            }

            var threeMFData = await Task.Run(() =>
                _threeMFCompiler.CompileMultiJob(_compiledGCode, template.Archive, template.GCodePath)
            );

            var topLevel = App.Current?.ApplicationLifetime is
                Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop
                ? desktop.MainWindow
                : null;

            if (topLevel == null)
            {
                AddLog("✗ Could not get main window reference");
                return;
            }

            var suggestedFileName = _compiledSuggestedFileName ?? $"compiled_{DateTime.Now:yyyyMMdd_HHmmss}.gcode.3mf";
            var saved = await _fileService.Save3MFAsync(topLevel, threeMFData, suggestedFileName);

            if (saved)
            {
                AddLog($"✓ Saved as: {suggestedFileName}");
                StatusMessage = "Export successful";
                if (_compiledJobs.Count > 0)
                {
                    MarkJobsStage(
                        _compiledJobs,
                        stage: "Saved",
                        detail: $"Job {_compiledJobs.Count}/{_compiledJobs.Count}",
                        percent: 100,
                        isProcessing: false);
                }
            }
            else
            {
                AddLog("⚠ Export cancelled");
                StatusMessage = "Export cancelled";
                if (_compiledJobs.Count > 0)
                {
                    MarkJobsStage(
                        _compiledJobs,
                        stage: "Compiled",
                        detail: $"Job {_compiledJobs.Count}/{_compiledJobs.Count}",
                        percent: 100,
                        isProcessing: false);
                }
            }
        }
        catch (Exception ex)
        {
            AddLog($"✗ Export error: {ex.Message}");
            StatusMessage = "Export error";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void ClearJobs()
    {
        Jobs.Clear();
        Logs.Clear();
        InvalidateCompiledOutput();
        OnPropertyChanged(nameof(HasLogs));
        AddLog("✓ Cleared all jobs");
        StatusMessage = "Ready";
    }

    [RelayCommand]
    private void ClearLogs()
    {
        Logs.Clear();
        OnPropertyChanged(nameof(HasLogs));
        StatusMessage = "Activity log cleared";
    }

    [RelayCommand]
    private void RemoveJob(ThreeMFJob job)
    {
        if (Jobs.Remove(job))
        {
            InvalidateCompiledOutput();
            AddLog($"✓ Removed job: {job.PlateName}");
            StatusMessage = $"Removed {job.PlateName}";
        }
    }

    [RelayCommand]
    private void MoveJobUp(ThreeMFJob job)
    {
        var index = Jobs.IndexOf(job);
        if (index > 0)
        {
            Jobs.Move(index, index - 1);
            AddLog($"↑ Moved '{job.PlateName}' up");
        }
    }

    [RelayCommand]
    private void MoveJobDown(ThreeMFJob job)
    {
        var index = Jobs.IndexOf(job);
        if (index < Jobs.Count - 1)
        {
            Jobs.Move(index, index + 1);
            AddLog($"↓ Moved '{job.PlateName}' down");
        }
    }

    [RelayCommand]
    private void SelectAllJobs()
    {
        foreach (var job in Jobs)
            job.IsSelected = true;

        UpdateSelectionStats();
        AddLog($"✓ Selected all {Jobs.Count} jobs");
    }

    [RelayCommand]
    private void DeselectAllJobs()
    {
        foreach (var job in Jobs)
            job.IsSelected = false;

        UpdateSelectionStats();
        AddLog("○ Deselected all jobs");
    }

    public async Task LoadFilesFromPathsAsync(IEnumerable<string> paths)
    {
        try
        {
            InvalidateCompiledOutput();
            IsBusy = true;
            StatusMessage = "Loading dropped files...";

            var pathList = paths.ToList();
            AddLog($"Processing {pathList.Count} dropped file(s)...");

            // Process each file
            var loadedCount = 0;
            for (var fileIndex = 0; fileIndex < pathList.Count; fileIndex++)
            {
                var path = pathList[fileIndex];
                var fileNumber = fileIndex + 1;
                try
                {
                    var result = await _fileService.LoadFileFromPathAsync(path);
                    if (result != null)
                    {
                        foreach (var job in result.Jobs)
                        {
                            job.ProgressStage = "Loaded";
                            job.ProgressDetail = $"File {fileNumber}/{pathList.Count}";
                            job.ProgressPercent = 100;
                            Jobs.Add(job);
                        }

                        loadedCount += result.Jobs.Length;
                        LogDiagnostics(result);
                    }
                }
                catch (Exception ex)
                {
                    AddLog($"✗ Failed to load {System.IO.Path.GetFileName(path)}: {ex.Message}");
                }
            }

            if (loadedCount > 0)
            {
                AddLog($"✓ Loaded {loadedCount} job(s) from dropped files");
                StatusMessage = $"Loaded {loadedCount} jobs";
            }
            else
            {
                AddLog("⚠ No valid jobs found in dropped files");
                StatusMessage = "No jobs loaded";
            }
        }
        catch (Exception ex)
        {
            AddLog($"✗ Error processing dropped files: {ex.Message}");
            StatusMessage = "Error loading files";
        }
        finally
        {
            IsBusy = false;
            IsDragOver = false;
        }
    }

    private void AddLog(string message)
    {
        var timestamp = DateTime.Now.ToString("HH:mm:ss");
        Logs.Insert(0, $"[{timestamp}] {message}");
        OnPropertyChanged(nameof(HasLogs));

        // Keep only last 100 log entries
        while (Logs.Count > 100)
        {
            Logs.RemoveAt(Logs.Count - 1);
        }
    }

    private void OnJobsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems != null)
        {
            foreach (var item in e.NewItems.OfType<ThreeMFJob>())
            {
                item.PropertyChanged += OnJobPropertyChanged;
            }
        }

        if (e.OldItems != null)
        {
            foreach (var item in e.OldItems.OfType<ThreeMFJob>())
            {
                item.PropertyChanged -= OnJobPropertyChanged;
            }
        }

        OnPropertyChanged(nameof(HasJobs));
        InvalidateCompiledOutput();
        UpdateSelectionStats();
    }

    private void OnJobPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ThreeMFJob.IsSelected))
        {
            InvalidateCompiledOutput();
            UpdateSelectionStats();
        }
    }

    private void UpdateSelectionStats()
    {
        OnPropertyChanged(nameof(TotalPrintTime));
        OnPropertyChanged(nameof(SelectedJobCount));
        OnPropertyChanged(nameof(HasSelectedTemplate));
        OnPropertyChanged(nameof(CompileJobsToolTip));
        CompileJobsCommand.NotifyCanExecuteChanged();
    }

    private void LogDiagnostics(FileLoadResult result)
    {
        foreach (var diagnostic in result.Diagnostics)
        {
            var prefix = diagnostic.Severity switch
            {
                FileLoadSeverity.Error => "✗",
                FileLoadSeverity.Warning => "⚠",
                _ => "i",
            };

            AddLog($"{prefix} {diagnostic}");
        }
    }

    private static void PrepareJobsForProcessing(IReadOnlyList<ThreeMFJob> jobs)
    {
        for (var i = 0; i < jobs.Count; i++)
        {
            jobs[i].IsProcessing = false;
            jobs[i].ProgressStage = "Queued";
            jobs[i].ProgressDetail = $"Job {i + 1}/{jobs.Count}";
            jobs[i].ProgressPercent = 0;
        }
    }

    private void UpdateCompileProgress(
        IReadOnlyList<ThreeMFJob> selectedJobs,
        CompileProgress progress)
    {
        var currentIndex = progress.JobIndex - 1;
        if (currentIndex < 0 || currentIndex >= selectedJobs.Count)
            return;

        for (var i = 0; i < selectedJobs.Count; i++)
        {
            var job = selectedJobs[i];
            var isCurrent = i == currentIndex;
            if (isCurrent)
            {
                job.IsProcessing = true;
                job.ProgressStage = progress.Stage;
                job.ProgressDetail = $"Job {progress.JobIndex}/{progress.TotalJobs}";
                job.ProgressPercent = progress.PercentComplete;
                StatusMessage = $"{progress.Stage}: {progress.PlateName} ({job.ProgressDetail})";
            }
            else if (job.IsProcessing)
            {
                job.IsProcessing = false;
            }
        }
    }

    private static void MarkJobsStage(
        IReadOnlyList<ThreeMFJob> jobs,
        string stage,
        string detail,
        double percent,
        bool isProcessing)
    {
        foreach (var job in jobs)
        {
            job.IsProcessing = isProcessing;
            job.ProgressStage = stage;
            job.ProgressDetail = detail;
            job.ProgressPercent = percent;
        }
    }

    private void InvalidateCompiledOutput()
    {
        if (!HasCompiledOutput && _compiledJobs.Count == 0)
            return;

        _compiledGCode = null;
        _compiledTemplate3MF = null;
        _compiledSuggestedFileName = null;
        _compiledJobs = Array.Empty<ThreeMFJob>();
        OnPropertyChanged(nameof(HasCompiledOutput));
        OnPropertyChanged(nameof(Export3MFToolTip));
        ExportCompiled3MFCommand.NotifyCanExecuteChanged();
    }
}
