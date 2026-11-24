using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;

namespace Mars.ExternalAppAgent
{
    /// <summary>
    /// Desktop automation implementation used by MARS Engine after it has resolved
    /// TestCase parameters and the dynamic data column into an absolute file path.
    /// </summary>
    public sealed class ExternalAppAgent : IExternalAppAgent
    {
        private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

        public ExternalAppResult OpenExternalFile(OpenExternalFileRequest request)
        {
            if (request == null)
            {
                return ExternalAppResult.Failed("InvalidRequest", "An open-file request is required.");
            }

            if (!IsWindows())
            {
                return ExternalAppResult.Failed("UnsupportedPlatform", "External file automation only supports Windows.");
            }

            if (string.IsNullOrWhiteSpace(request.FilePath) || !IsAbsolutePath(request.FilePath))
            {
                return ExternalAppResult.Failed("InvalidPath", "FilePath must be an absolute path.");
            }

            if (!File.Exists(request.FilePath))
            {
                return FailureWithDesktopCapture("FileNotFound", $"The file does not exist: {request.FilePath}", request.ScreenshotDirectory);
            }

            var application = ResolveApplication(request.Application, request.FilePath);
            if (application == OfficeApplication.AutoDetect)
            {
                return FailureWithDesktopCapture("UnsupportedFileType", $"Unsupported Office file extension: {Path.GetExtension(request.FilePath)}", request.ScreenshotDirectory);
            }

            try
            {
                using (var launcher = StartOfficeApplication(application, request.FilePath))
                {
                    var timeout = request.Timeout ?? DefaultTimeout;
                    var target = WaitForOfficeWindow(application, request.FilePath, timeout);
                    if (target == null)
                    {
                        var imagePath = TryCaptureDesktop(request.ScreenshotDirectory, null);
                        return ExternalAppResult.Failed(
                            "WindowNotAvailable",
                            $"The {application} process started but did not create a main window within {timeout.TotalSeconds:0} seconds.",
                            null,
                            imagePath);
                    }

                    MaximizeTargetWindow(target.WindowHandle,target.ProcessId);
                    return ExternalAppResult.Succeeded(target.ProcessId);
                }
            }
            catch (Exception exception)
            {
                return FailureWithDesktopCapture("OpenFailed", exception.Message, request.ScreenshotDirectory, exception.ToString());
            }
        }

        public ExternalAppResult ActiveProcess(ActiveProcessRequest request)
        {
            if (request == null)
            {
                return ExternalAppResult.Failed("InvalidRequest", "An active-process request is required.");
            }

            if (string.IsNullOrWhiteSpace(request.WindowTitlePrefix) || string.IsNullOrWhiteSpace(request.ProcessName))
            {
                return ExternalAppResult.Failed("InvalidRequest", "WindowTitlePrefix and ProcessName are required.");
            }

            if (!IsWindows())
            {
                return ExternalAppResult.Failed("UnsupportedPlatform", "External process automation only supports Windows.");
            }

            try
            {
                var timeout = request.Timeout ?? DefaultTimeout;
                var target = WaitForMatchingProcessWindow(request.WindowTitlePrefix, request.ProcessName, timeout);
                if (target == null)
                {
                    return ExternalAppResult.Failed(
                        "WindowNotAvailable",
                        $"No visible {request.ProcessName} window with a title starting with '{request.WindowTitlePrefix}' was found within {timeout.TotalSeconds:0} seconds.");
                }
                MaximizeTargetWindow(target.WindowHandle,target.ProcessId);
                return ExternalAppResult.Succeeded(target.ProcessId);
            }
            catch (Exception exception)
            {
                return ExternalAppResult.Failed("ActivateFailed", exception.Message, errorDetail: exception.ToString());
            }
        }

        public ExternalAppResult CaptureProcess(CaptureProcessRequest request)
        {
            if (request == null || request.ProcessId <= 0)
            {
                return ExternalAppResult.Failed("InvalidRequest", "A valid process ID is required.");
            }

            if (!IsWindows())
            {
                return ExternalAppResult.Failed("UnsupportedPlatform", "External file automation only supports Windows.", request.ProcessId);
            }

            try
            {
                using (var process = Process.GetProcessById(request.ProcessId))
                {
                    var target = WaitForProcessWindow(process, request.Timeout ?? DefaultTimeout);
                    if (target == null)
                    {
                        return ExternalAppResult.Failed(
                            "WindowNotAvailable",
                            $"The process {request.ProcessId} does not have a capturable main window.",
                            request.ProcessId,
                            TryCaptureDesktop(request.ScreenshotDirectory, request.ProcessId));
                    }

                    MaximizeTargetWindow(target.WindowHandle, target.ProcessId);
                    return ExternalAppResult.Succeeded(request.ProcessId, CaptureWindow(target.WindowHandle, request.ScreenshotDirectory, request.ProcessId));
                }
            }
            catch (ArgumentException)
            {
                return ExternalAppResult.Failed("ProcessNotFound", $"The process {request.ProcessId} no longer exists.", request.ProcessId);
            }
            catch (Exception exception)
            {
                return ExternalAppResult.Failed(
                    "CaptureFailed",
                    exception.Message,
                    request.ProcessId,
                    TryCaptureDesktop(request.ScreenshotDirectory, request.ProcessId),
                    exception.ToString());
            }
        }

        public ExternalAppResult CloseProcess(CloseProcessRequest request)
        {
            if (request == null || request.ProcessId <= 0)
            {
                return ExternalAppResult.Failed("InvalidRequest", "A valid process ID is required.");
            }

            try
            {
                using (var process = Process.GetProcessById(request.ProcessId))
                {
                    if (!process.HasExited)
                    {
                        process.CloseMainWindow();
                        if (!process.WaitForExit((int)(request.Timeout ?? DefaultTimeout).TotalMilliseconds))
                        {
                            process.Kill();
                            process.WaitForExit((int)DefaultTimeout.TotalMilliseconds);
                        }
                    }

                    return ExternalAppResult.Succeeded(request.ProcessId);
                }
            }
            catch (ArgumentException)
            {
                return ExternalAppResult.Succeeded(request.ProcessId);
            }
            catch (Exception exception)
            {
                return ExternalAppResult.Failed("CloseFailed", exception.Message, request.ProcessId, errorDetail: exception.ToString());
            }
        }

        public ExternalAppResult LeftMouseClick(LeftMouseClickRequest request)
        {
            if (request == null)
            {
                return ExternalAppResult.Failed("InvalidRequest", "A left-mouse-click request is required.");
            }

            if (!IsWindows())
            {
                return ExternalAppResult.Failed("UnsupportedPlatform", "Left mouse click only supports Windows.");
            }

            try
            {
                int clickCount = request.ClickCount <= 0 ? 1 : request.ClickCount;
                if (clickCount > 2) clickCount = 2;

                // Absolute screen pixels: move cursor, then click at current position (no ABSOLUTE flag).
                NativeMethods.SetCursorPos(request.X - 5, request.Y - 5);
                Thread.Sleep(50);
                NativeMethods.SetCursorPos(request.X, request.Y);
                Thread.Sleep(50);

                for (int i = 0; i < clickCount; i++)
                {
                    NativeMethods.mouse_event(NativeMethods.MouseEventfLeftDown, 0, 0, 0, UIntPtr.Zero);
                    Thread.Sleep(50);
                    NativeMethods.mouse_event(NativeMethods.MouseEventfLeftUp, 0, 0, 0, UIntPtr.Zero);
                    if (i + 1 < clickCount)
                    {
                        Thread.Sleep(80);
                    }
                }

                Thread.Sleep(50);
                return ExternalAppResult.Succeeded();
            }
            catch (Exception exception)
            {
                return ExternalAppResult.Failed("LeftMouseClickFailed", exception.Message, errorDetail: exception.ToString());
            }
        }

        private static Process StartOfficeApplication(OfficeApplication application, string filePath)
        {
            var process = Process.Start(new ProcessStartInfo
            {
                // The application was validated from the extension above. Shell execution
                // uses its registered Office association and does not require EXCEL.EXE,
                // WINWORD.EXE, or POWERPNT.EXE to be available on PATH.
                FileName = filePath,
                UseShellExecute = true
            });

            if (process == null)
            {
                throw new InvalidOperationException($"Unable to start the registered {application} application.");
            }

            return process;
        }

        private static OfficeApplication ResolveApplication(OfficeApplication requestedApplication, string filePath)
        {
            if (requestedApplication != OfficeApplication.AutoDetect)
            {
                return requestedApplication;
            }

            switch (Path.GetExtension(filePath).ToLowerInvariant())
            {
                case ".doc":
                case ".docx":
                case ".docm":
                case ".rtf":
                    return OfficeApplication.Word;
                case ".xls":
                case ".xlsx":
                case ".xlsm":
                case ".csv":
                    return OfficeApplication.Excel;
                case ".ppt":
                case ".pptx":
                case ".pptm":
                    return OfficeApplication.PowerPoint;
                default:
                    return OfficeApplication.AutoDetect;
            }
        }

        private static WindowTarget WaitForOfficeWindow(OfficeApplication application, string filePath, TimeSpan timeout)
        {
            var processName = application == OfficeApplication.Word
                ? "WINWORD"
                : application == OfficeApplication.Excel
                    ? "EXCEL"
                    : "POWERPNT";
            var expectedTitle = Path.GetFileNameWithoutExtension(filePath);
            var deadline = DateTime.UtcNow + timeout;
            WindowTarget fallback = null;

            while (DateTime.UtcNow < deadline)
            {
                foreach (var process in Process.GetProcessesByName(processName))
                {
                    using (process)
                    {
                        var target = GetProcessWindow(process);
                        if (target == null)
                        {
                            continue;
                        }

                        fallback = fallback ?? target;
                        if (NativeMethods.GetWindowTitle(target.WindowHandle).IndexOf(expectedTitle, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            return target;
                        }
                    }
                }

                Thread.Sleep(200);
            }

            return fallback;
        }

        private static WindowTarget WaitForMatchingProcessWindow(string windowTitlePrefix, string processName, TimeSpan timeout)
        {
            var normalizedProcessName = NormalizeProcessName(processName);
            var titleMatches = CreateTitleMatcher(windowTitlePrefix);
            var isWinWord = string.Equals(normalizedProcessName, "WINWORD", StringComparison.OrdinalIgnoreCase);
            var deadline = DateTime.UtcNow + timeout;
            while (DateTime.UtcNow < deadline)
            {
                foreach (var process in Process.GetProcessesByName(normalizedProcessName))
                {
                    using (process)
                    {
                        // WINWORD can own multiple document windows; MainWindowHandle may not be the
                        // target document, so locate the visible top-level window by title.
                        if (isWinWord)
                        {
                            var handle = NativeMethods.FindTopLevelWindow(process.Id, titleMatches);
                            if (handle != IntPtr.Zero)
                            {
                                return new WindowTarget(process.Id, handle);
                            }

                            continue;
                        }

                        var target = GetProcessWindow(process);
                        if (target != null && titleMatches(NativeMethods.GetWindowTitle(target.WindowHandle)))
                        {
                            return target;
                        }
                    }
                }

                Thread.Sleep(200);
            }

            return null;
        }

        /// <summary>
        /// WindowTitlePrefix from the test step is a regex; fall back to StartsWith if the pattern is invalid.
        /// </summary>
        private static Func<string, bool> CreateTitleMatcher(string windowTitlePrefix)
        {
            try
            {
                var regex = new Regex(windowTitlePrefix, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                return title => regex.IsMatch(title ?? string.Empty);
            }
            catch (ArgumentException)
            {
                return title => (title ?? string.Empty)
                    .StartsWith(windowTitlePrefix, StringComparison.OrdinalIgnoreCase);
            }
        }

        private static WindowTarget WaitForProcessWindow(Process process, TimeSpan timeout)
        {
            var deadline = DateTime.UtcNow + timeout;
            while (DateTime.UtcNow < deadline)
            {
                if (process.HasExited)
                {
                    return null;
                }

                var target = GetProcessWindow(process);
                if (target != null)
                {
                    return target;
                }

                Thread.Sleep(200);
            }

            return null;
        }

        private static WindowTarget GetProcessWindow(Process process)
        {
            process.Refresh();
            var handle = process.MainWindowHandle;
            if (handle == IntPtr.Zero)
            {
                handle = NativeMethods.FindTopLevelWindow(process.Id);
            }

            return handle == IntPtr.Zero ? null : new WindowTarget(process.Id, handle);
        }

        private static void MaximizeTargetWindow(IntPtr windowHandle, int processId)
        {
            NativeMethods.AllowSetForegroundWindow((uint)processId);
            NativeMethods.ShowWindow(windowHandle, NativeMethods.SwMaximize);
            NativeMethods.SetForegroundWindow(windowHandle);
            NativeMethods.BringWindowToTop(windowHandle);
            NativeMethods.SetWindowPos(windowHandle, NativeMethods.HwndTopmost, 0, 0, 0, 0,
                NativeMethods.SwpNoMove | NativeMethods.SwpNoSize);
            Thread.Sleep(250);
        }

        private static string CaptureWindow(IntPtr windowHandle, string screenshotDirectory, int processId)
        {
            var previousDpiContext = NativeMethods.EnablePerMonitorDpiAwareness();
            try
            {
                if (!NativeMethods.GetWindowRect(windowHandle, out var rect))
                {
                    throw new InvalidOperationException("Unable to determine the external application window bounds.");
                }

                var width = rect.Right - rect.Left;
                var height = rect.Bottom - rect.Top;
                if (width <= 0 || height <= 0)
                {
                    throw new InvalidOperationException("The external application window has invalid bounds.");
                }

                var imagePath = CreateImagePath(screenshotDirectory, processId);
                using (var bitmap = new Bitmap(width, height))
                using (var graphics = Graphics.FromImage(bitmap))
                {
                    graphics.CopyFromScreen(rect.Left, rect.Top, 0, 0, new Size(width, height), CopyPixelOperation.SourceCopy);
                    bitmap.Save(imagePath, ImageFormat.Png);
                }

                return imagePath;
            }
            finally
            {
                NativeMethods.RestoreDpiAwareness(previousDpiContext);
            }
        }

        private static ExternalAppResult FailureWithDesktopCapture(string errorCode, string message, string screenshotDirectory, string errorDetail = null)
        {
            return ExternalAppResult.Failed(errorCode, message, imagePath: TryCaptureDesktop(screenshotDirectory, null), errorDetail: errorDetail);
        }

        private static string TryCaptureDesktop(string screenshotDirectory, int? processId)
        {
            try
            {
                var previousDpiContext = NativeMethods.EnablePerMonitorDpiAwareness();
                try
                {
                    var bounds = NativeMethods.GetVirtualScreenBounds();
                    var imagePath = CreateImagePath(screenshotDirectory, processId);
                    using (var bitmap = new Bitmap(bounds.Width, bounds.Height))
                    using (var graphics = Graphics.FromImage(bitmap))
                    {
                        graphics.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);
                        bitmap.Save(imagePath, ImageFormat.Png);
                    }

                    return imagePath;
                }
                finally
                {
                    NativeMethods.RestoreDpiAwareness(previousDpiContext);
                }
            }
            catch
            {
                return null;
            }
        }

        private static string CreateImagePath(string requestedDirectory, int? processId)
        {
            var directory = string.IsNullOrWhiteSpace(requestedDirectory)
                ? Path.Combine(Path.GetTempPath(), "MARS", "ExternalScreenshots")
                : requestedDirectory;
            Directory.CreateDirectory(directory);
            var processPart = processId.HasValue ? processId.Value.ToString() : "desktop";
            return Path.Combine(directory, $"external_{processPart}_{DateTime.UtcNow:yyyyMMdd_HHmmss_fff}.png");
        }

        private static bool IsWindows()
        {
            return Environment.OSVersion.Platform == PlatformID.Win32NT;
        }

        private static bool IsAbsolutePath(string path)
        {
            return Path.IsPathRooted(path) && Path.GetFullPath(path) == path;
        }

        private static string NormalizeProcessName(string processName)
        {
            var normalized = Path.GetFileNameWithoutExtension(processName.Trim());
            return string.Equals(normalized, "Word", StringComparison.OrdinalIgnoreCase) ? "WINWORD" : normalized;
        }

        private sealed class WindowTarget
        {
            public WindowTarget(int processId, IntPtr windowHandle)
            {
                ProcessId = processId;
                WindowHandle = windowHandle;
            }

            public int ProcessId { get; }
            public IntPtr WindowHandle { get; }
        }

    }
}
