namespace Mars.ExternalAppAgent
{
    /// <summary>
    /// Per-test-execution PID holder for Engine keyword handlers. Create one instance
    /// for each Engine execution session; it must never be shared between runs.
    /// </summary>
    public sealed class ExternalAppExecutionSession
    {
        private readonly IExternalAppAgent _agent;

        public ExternalAppExecutionSession(IExternalAppAgent agent)
        {
            _agent = agent ?? throw new System.ArgumentNullException(nameof(agent));
        }

        public int? CurrentProcessId { get; private set; }

        public ExternalAppResult Open(OpenExternalFileRequest request)
        {
            var result = _agent.OpenExternalFile(request);
            CurrentProcessId = result.Success ? result.ProcessId : null;
            return result;
        }

        public ExternalAppResult Active(ActiveProcessRequest request)
        {
            var result = _agent.ActiveProcess(request);
            if (result.Success)
            {
                CurrentProcessId = result.ProcessId;
            }

            return result;
        }

        public ExternalAppResult Snapshot(string screenshotDirectory, System.TimeSpan? timeout = null)
        {
            if (!CurrentProcessId.HasValue)
            {
                return ExternalAppResult.Failed("NoExternalProcess", "ActiveProcess has not selected an external process for this test session.");
            }

            return _agent.CaptureProcess(new CaptureProcessRequest
            {
                ProcessId = CurrentProcessId.Value,
                ScreenshotDirectory = screenshotDirectory,
                Timeout = timeout
            });
        }

        public ExternalAppResult SnapshotAndClose(string screenshotDirectory, System.TimeSpan? timeout = null)
        {
            return Snapshot(screenshotDirectory, timeout);
        }

        public ExternalAppResult Close(int? processId = null, System.TimeSpan? timeout = null)
        {
            var targetProcessId = processId ?? CurrentProcessId;
            if (!targetProcessId.HasValue)
            {
                return ExternalAppResult.Failed("NoExternalProcess", "ActiveProcess has not selected an external process for this test session.");
            }

            var result = _agent.CloseProcess(new CloseProcessRequest
            {
                ProcessId = targetProcessId.Value,
                Timeout = timeout
            });

            if (result.Success && CurrentProcessId == targetProcessId)
            {
                CurrentProcessId = null;
            }

            return result;
        }
    }
}
