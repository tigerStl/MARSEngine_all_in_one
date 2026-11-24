using System;
using System.IO;
using log4net;
using log4net.Appender;
using log4net.Core;
using log4net.Layout;
using log4net.Repository.Hierarchy;
using Newtonsoft.Json;

namespace MarsDefaultAgent.Logging
{
    public static class LogHelper
    {
        private static ILog? _logger;

        public static void Init(string? logFolder = null)
        {
            try
            {
                if (_logger != null) return; // already initialized

                var baseDir = AppContext.BaseDirectory ?? AppDomain.CurrentDomain.BaseDirectory;
                var folder = string.IsNullOrWhiteSpace(logFolder)
                    ? Path.Combine(baseDir, "log")
                    : logFolder!;

                Directory.CreateDirectory(folder);

                var layout = new PatternLayout();
                // Format: [LEVEL] yyyyMMdd-HH:mm:ss fff [FileName][Line-number] Message\nException
                layout.ConversionPattern = "[%level] %date{yyyyMMdd-HH:mm:ss fff} [%file][%line] %message%newline%exception";
                layout.ActivateOptions();

                var appender = new RollingFileAppender
                {
                    Name = "RollingFileAppender",
                    File = Path.Combine(folder, "agent.log"),
                    AppendToFile = true,
                    RollingStyle = RollingFileAppender.RollingMode.Composite,
                    DatePattern = ".yyyyMMdd", // daily
                    MaxSizeRollBackups = 10,
                    MaximumFileSize = "10MB",
                    StaticLogFileName = true,
                    LockingModel = new FileAppender.MinimalLock(),
                    Layout = layout,
                    Threshold = Level.Info
                };

                appender.ActivateOptions();

                var hierarchy = (Hierarchy)log4net.LogManager.GetRepository();
                hierarchy.Root.AddAppender(appender);
                hierarchy.Root.Level = Level.Info;
                hierarchy.Configured = true;

                _logger = LogManager.GetLogger(typeof(LogHelper));

                Info($"Log initialized. Path={folder}  File=agent.log  MaxBackups=10  MaxSize=10MB");
            }
            catch
            {
                // swallow - logging init should not throw to caller
            }
        }

        public static void Info(string message)
        {
            try
            {
                _logger?.Info(message);
            }
            catch { }
        }

        public static void Warn(string message)
        {
            try
            {
                _logger?.Warn(message);
            }
            catch { }
        }

        public static void Error(string message, Exception? ex = null)
        {
            try
            {
                if (ex == null)
                {
                    _logger?.Error(message);
                }
                else
                {
                    _logger?.Error(message + "\n" + ex.ToString());
                }
            }
            catch { }
        }

        public static void LogMethodEntry(string methodName, object? parameters = null)
        {
            try
            {
                var paramText = parameters == null ? "" : JsonConvert.SerializeObject(parameters);
                Info($"Enter {methodName} Params: {paramText}");
            }
            catch { }
        }
    }
}
