using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace WinUiAutomation.Runtime.Tests;

internal static class ExceptionAssert
{
    public static TException Throws<TException>(Action action) where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException exception)
        {
            return exception;
        }
        catch (Exception exception)
        {
            throw new AssertFailedException($"Expected {typeof(TException).FullName}, but {exception.GetType().FullName} was thrown.", exception);
        }

        throw new AssertFailedException($"Expected {typeof(TException).FullName} to be thrown, but no exception was thrown.");
    }

    public static async Task<TException> ThrowsAsync<TException>(Func<Task> action) where TException : Exception
    {
        try
        {
            await action();
        }
        catch (TException exception)
        {
            return exception;
        }
        catch (Exception exception)
        {
            throw new AssertFailedException($"Expected {typeof(TException).FullName}, but {exception.GetType().FullName} was thrown.", exception);
        }

        throw new AssertFailedException($"Expected {typeof(TException).FullName} to be thrown, but no exception was thrown.");
    }
}
