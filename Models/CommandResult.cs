namespace CMCore.Mobile.Models;

public record CommandResult(
    string Output,
    string Error,
    int? ExitCode,
    TimeSpan Duration);