using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using ShinyBotHunter.Controllers;

namespace ShinyBotHunter.Tests
{
    public class ControllerExceptionFilterTests
    {
        [Fact]
        public void ArgumentException_IsA400WithItsMessage_LoggedAsWarning()
        {
            AssertRefusal(new ArgumentException("Ruby has no female forms preset"));
        }

        [Fact]
        public void InvalidOperationException_IsA400WithItsMessage_LoggedAsWarning()
        {
            AssertRefusal(new InvalidOperationException("No bot at position 3."));
        }

        [Fact]
        public void FileNotFoundException_IsA400WithItsMessage_LoggedAsWarning()
        {
            AssertRefusal(new FileNotFoundException("Could not find the save."));
        }

        [Fact]
        public void OtherException_IsAnEmpty500_LoggedWithTheException()
        {
            var logger = new RecordingLogger();
            var failure = new NullReferenceException("boom");
            var context = ContextFor(failure);

            new ControllerExceptionFilter(logger).OnException(context);

            var result = Assert.IsType<ContentResult>(context.Result);
            Assert.Equal(500, result.StatusCode);
            Assert.Null(result.Content);
            Assert.True(context.ExceptionHandled);
            var entry = Assert.Single(logger.Entries);
            Assert.Equal(LogLevel.Error, entry.Level);
            Assert.Same(failure, entry.Exception);
        }

        private static void AssertRefusal(Exception refusal)
        {
            var logger = new RecordingLogger();
            var context = ContextFor(refusal);

            new ControllerExceptionFilter(logger).OnException(context);

            var result = Assert.IsType<BadRequestObjectResult>(context.Result);
            Assert.Equal(refusal.Message, result.Value);
            Assert.True(context.ExceptionHandled);
            var entry = Assert.Single(logger.Entries);
            Assert.Equal(LogLevel.Warning, entry.Level);
            Assert.Same(refusal, entry.Exception);
        }

        private static ExceptionContext ContextFor(Exception exception)
            => new(new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor()), [])
            {
                Exception = exception
            };

        private class RecordingLogger : ILogger<ControllerExceptionFilter>
        {
            public List<(LogLevel Level, Exception? Exception)> Entries { get; } = new();

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                Entries.Add((logLevel, exception));
            }
        }
    }
}
