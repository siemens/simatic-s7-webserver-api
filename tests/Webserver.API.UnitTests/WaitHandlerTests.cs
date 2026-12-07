using NUnit.Framework;
using Siemens.Simatic.S7.Webserver.API.Services.HelperHandlers;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Webserver.API.UnitTests
{
    public class WaitHandlerTests
    {

        [Test]
        public void WaitHandler_CancellationToken_ShouldThrowOperationCanceledException()
        {
            // Arrange
            var waitHandler = new WaitHandler(TimeSpan.FromSeconds(30));
            using (var cancellationTokenSource = new CancellationTokenSource())
            {
                cancellationTokenSource.Cancel(); // Cancel the token immediately
                                                  // Act & Assert
                Assert.Throws<OperationCanceledException>(() =>
                {
                    waitHandler.ForTrue(() => true, "Condition should be true", cancellationTokenSource.Token);
                });
            }
        }


        [Test]
        public void WaitHandler_ThrowsAfterTime_IncludingErrorInfo()
        {
            // Arrange
            var waitHandler = new WaitHandler(TimeSpan.FromMilliseconds(40));
            // Act & Assert
            var exc = Assert.Throws<TimeoutException>(() =>
            {
                waitHandler.ForTrue(() =>
                {
                    throw new InvalidOperationException("Test exception for WaitHandler timeout scenario");
                });
            });
            Assert.That(exc.InnerException.Message, Contains.Substring("Test"));
            Assert.That(exc.InnerException is InvalidOperationException);
        }

        [Test]
        public void WaitHandler_WorksWhenReturningTrue()
        {
            // Arrange
            var waitHandler = new WaitHandler(TimeSpan.FromMilliseconds(10));
            // Act & Assert
            var ts = waitHandler.ForTrue(() =>
            {
                return true;
            });
            Assert.That(ts, Is.LessThan(TimeSpan.FromMilliseconds(100)));
        }

        [Test]
        public void WaitHandler_ThrowsAfterTime_SleepsWhenNecessary()
        {
            // Arrange
            var waitHandler = new WaitHandler(TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(10));
            // Act & Assert
            var exc = Assert.Throws<TimeoutException>(() =>
            {
                waitHandler.ForTrue(() =>
                {
                    return false;
                });
            });
            Assert.That(exc.ToString(), Contains.Substring($"{TimeSpan.FromMilliseconds(20)}"));
            Assert.That(exc.ToString(), Contains.Substring($"{TimeSpan.FromMilliseconds(10)}"));
        }

        [Test]
        public async Task ForTrueAsync_IncompleteCondition_ReturnsBeforeConditionCompletes()
        {
            var waitHandler = new WaitHandler(TimeSpan.FromSeconds(5));
            var condition = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var wait = waitHandler.ForTrueAsync(() => condition.Task);
            Assert.That(wait.IsCompleted, Is.False);
            condition.SetResult(true);
            await wait;
        }

        [Test]
        public void ForTrueAsync_ConditionThrows_IncludesLastExceptionInTimeout()
        {
            var waitHandler = new WaitHandler(TimeSpan.FromMilliseconds(40));
            var expected = new InvalidOperationException("condition failed");
            var exception = Assert.ThrowsAsync<TimeoutException>(() =>
                waitHandler.ForTrueAsync(() => Task.FromException<bool>(expected)));
            Assert.That(exception.InnerException, Is.SameAs(expected));
        }
    }
}

