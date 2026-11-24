using System;

namespace Mars.ExternalAppAgent
{
    public enum OfficeApplication
    {
        AutoDetect = 0,
        Word,
        Excel,
        PowerPoint
    }

    public sealed class OpenExternalFileRequest
    {
        public string FilePath { get; set; }
        public OfficeApplication Application { get; set; } = OfficeApplication.AutoDetect;
        public string ScreenshotDirectory { get; set; }
        public TimeSpan? Timeout { get; set; }
    }

    public sealed class CaptureProcessRequest
    {
        public int ProcessId { get; set; }
        public string ScreenshotDirectory { get; set; }
        public TimeSpan? Timeout { get; set; }
    }

    public sealed class ActiveProcessRequest
    {
        public string WindowTitlePrefix { get; set; }
        public string ProcessName { get; set; }
        public TimeSpan? Timeout { get; set; }
    }

    public sealed class CloseProcessRequest
    {
        public int ProcessId { get; set; }
        public TimeSpan? Timeout { get; set; }
    }

    /// <summary>
    /// Absolute screen-coordinate left click requested by injected app-side keywords
    /// (e.g. ClickMenuIcon with Parameter OutterPocess / OutterPocess:2 / OP / OP:2).
    /// ClickCount: 1 (default) = single click, 2 = double click.
    /// </summary>
    public sealed class LeftMouseClickRequest
    {
        public int X { get; set; }
        public int Y { get; set; }
        /// <summary>1 = single click (default); 2 = double click.</summary>
        public int ClickCount { get; set; } = 1;
    }

    public sealed class ExternalAppResult
    {
        public bool Success { get; set; }
        public int? ProcessId { get; set; }
        public string ImagePath { get; set; }
        public string ErrorCode { get; set; }
        public string ErrorMessage { get; set; }
        public string ErrorDetail { get; set; }

        public static ExternalAppResult Succeeded(int? processId = null, string imagePath = null)
        {
            return new ExternalAppResult
            {
                Success = true,
                ProcessId = processId,
                ImagePath = imagePath
            };
        }

        public static ExternalAppResult Failed(
            string errorCode,
            string errorMessage,
            int? processId = null,
            string imagePath = null,
            string errorDetail = null)
        {
            return new ExternalAppResult
            {
                Success = false,
                ProcessId = processId,
                ImagePath = imagePath,
                ErrorCode = errorCode,
                ErrorMessage = errorMessage,
                ErrorDetail = errorDetail
            };
        }

        public ExternalKeywordResponse ToKeywordResponse()
        {
            return Success
                ? ExternalKeywordResponse.Succeeded(ProcessId)
                : ExternalKeywordResponse.Failed(ErrorMessage, ErrorDetail ?? ErrorMessage);
        }
    }

    /// <summary>
    /// Serialization contract returned to Engine keyword callers.
    /// status:FAILED|SUCESS
    /// message:ERROR MESSAGE if status is SUCESS
    ///         SUCESS if status is SUCESS
    /// ExternalData: STACKTRACE if status is SUCESS
    /// </summary>
    public sealed class ExternalKeywordResponse
    {
        public string status { get; set; }
        public string message { get; set; }
        public object ExternalData { get; set; }

        public static ExternalKeywordResponse Succeeded(int? processId)
        {
            return new ExternalKeywordResponse
            {
                status = "Ok",
                message = "Success",
                ExternalData = processId
            };
        }

        public static ExternalKeywordResponse Failed(string errorMessage, string errorDetail)
        {
            return new ExternalKeywordResponse
            {
                status = "Failed",
                message = errorMessage,
                ExternalData = errorDetail
            };
        }
    }

    public interface IExternalAppAgent
    {
        ExternalAppResult OpenExternalFile(OpenExternalFileRequest request);
        ExternalAppResult ActiveProcess(ActiveProcessRequest request);
        ExternalAppResult CaptureProcess(CaptureProcessRequest request);
        ExternalAppResult CloseProcess(CloseProcessRequest request);
        ExternalAppResult LeftMouseClick(LeftMouseClickRequest request);
    }
}
