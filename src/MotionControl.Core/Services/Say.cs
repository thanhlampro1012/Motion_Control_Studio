namespace MotionControl.Core.Services;

/// <summary>
/// One place that decides which language the user reads. The app sets <see cref="English"/> once at start
/// and again when the user changes it; Vietnamese is the default everywhere else (tests, command line).
/// </summary>
public static class Say
{
    public static bool English { get; set; }

    public static string It(string vi, string en) => English ? en : vi;
}
