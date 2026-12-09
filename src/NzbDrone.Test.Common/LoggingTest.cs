using System;
using System.IO;
using NLog;
using NLog.Config;
using NLog.Targets;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Instrumentation;

namespace NzbDrone.Test.Common
{
    public abstract class LoggingTest
    {
        private static readonly object _initLock = new object();
        protected static readonly Logger TestLogger = NzbDroneLogger.GetLogger("TestLogger");

        protected static void InitLogging()
        {
            new StartupContext();

            lock (_initLock)
            {
                if (LogManager.Configuration == null || LogManager.Configuration.AllTargets.None(c => c is ExceptionVerification))
                {
                    // Fixtures run in parallel, so never edit the live configuration: build it, then swap it in.
                    var configuration = new LoggingConfiguration();

                    Enum.TryParse<TestLogOutput>(Environment.GetEnvironmentVariable("GAMARR_TESTS_LOG_OUTPUT"), out var logOutput);

                    RegisterSentryLogger(configuration);

                    switch (logOutput)
                    {
                        case TestLogOutput.Console:
                            RegisterConsoleLogger(configuration);
                            break;
                        case TestLogOutput.File:
                            RegisterFileLogger(configuration);
                            break;
                    }

                    RegisterExceptionVerification(configuration);

                    LogManager.Configuration = configuration;
                }
            }
        }

        private static void RegisterConsoleLogger(LoggingConfiguration configuration)
        {
            var consoleTarget = new ConsoleTarget { Layout = "${date:format=HH\\:mm\\:ss.f} ${level}: ${message} ${exception}" };
            configuration.AddTarget(consoleTarget.GetType().Name, consoleTarget);
            configuration.LoggingRules.Add(new LoggingRule("*", LogLevel.Trace, consoleTarget));
        }

        private static void RegisterFileLogger(LoggingConfiguration configuration)
        {
            const string layout = @"${level}|${message}${onexception:inner=${newline}${newline}${exception:format=ToString}${newline}}";

            var fileTarget = new FileTarget();

            fileTarget.Name = "Test File Logger";
            fileTarget.FileName = Path.Combine(TestContext.CurrentContext.WorkDirectory, "TestLog.txt");
            fileTarget.AutoFlush = false;
            fileTarget.KeepFileOpen = true;
            fileTarget.Layout = layout;

            configuration.AddTarget(fileTarget.GetType().Name, fileTarget);
            configuration.LoggingRules.Add(new LoggingRule("*", LogLevel.Trace, fileTarget));
        }

        private static void RegisterSentryLogger(LoggingConfiguration configuration)
        {
            // Register a null target for sentry logs, so they aren't caught by other loggers.
            var loggingRuleSentry = new LoggingRule("Sentry", LogLevel.Debug, new NullTarget()) { Final = true };
            configuration.LoggingRules.Insert(0, loggingRuleSentry);
        }

        private static void RegisterExceptionVerification(LoggingConfiguration configuration)
        {
            var exceptionVerification = new ExceptionVerification();
            configuration.AddTarget("ExceptionVerification", exceptionVerification);
            configuration.LoggingRules.Add(new LoggingRule("*", LogLevel.Warn, exceptionVerification));
        }

        [SetUp]
        public void LoggingTestSetup()
        {
            InitLogging();
            ExceptionVerification.Reset();
            TestLogger.Info("--- Start: {0} ---", TestContext.CurrentContext.Test.FullName);
        }

        [TearDown]
        public void LoggingDownBase()
        {
            // can't use because of a bug in mono with 2.6.2,
            // https://bugs.launchpad.net/nunitv2/+bug/1076932
            if (BuildInfo.IsDebug && TestContext.CurrentContext.Result.Outcome == ResultState.Success)
            {
                ExceptionVerification.AssertNoUnexpectedLogs();
            }

            TestLogger.Info("--- End: {0} ---", TestContext.CurrentContext.Test.FullName);
        }
    }
}
