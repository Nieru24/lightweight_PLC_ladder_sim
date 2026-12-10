// A tiny stand-in for the parts of xUnit these tests use, so no NuGet packages are needed.
// To switch to real xUnit: delete this file and add the packages to the .csproj.
using System.Reflection;

namespace Xunit
{
    [AttributeUsage(AttributeTargets.Method)]
    public class FactAttribute : Attribute { }

    public sealed class TheoryAttribute : FactAttribute { }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class InlineDataAttribute(params object[] data) : Attribute
    {
        public object[] Data { get; } = data;
    }

    public static class Assert
    {
        public static void True(bool value) { if (!value) Fail("expected true"); }
        public static void False(bool value) { if (value) Fail("expected false"); }

        public static void Equal<T>(T expected, T actual)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                Fail($"expected {expected}, got {actual}");
        }

        public static void Empty<T>(IEnumerable<T> items)
        {
            if (items.Any()) Fail("expected empty, got: " + string.Join("; ", items));
        }

        public static void Contains<T>(IEnumerable<T> items, Predicate<T> match)
        {
            if (!items.Any(i => match(i))) Fail("no matching item in: " + string.Join("; ", items));
        }

        public static void Throws<TException>(Func<object?> action) where TException : Exception
        {
            try { action(); }
            catch (TException) { return; }
            Fail($"expected {typeof(TException).Name}");
        }

        private static void Fail(string message) => throw new Exception(message);
    }
}

namespace LadderSim.Tests
{
    internal static class Runner
    {
        [STAThread]
        private static int Main()
        {
            // Must happen before any test creates a control.
            System.Windows.Forms.Application.EnableVisualStyles();
            System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);
            int passed = 0, failed = 0;
            foreach (var type in Assembly.GetExecutingAssembly().GetTypes())
                foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (method.GetCustomAttribute<Xunit.FactAttribute>() is null) continue;
                    var cases = method.GetCustomAttributes<Xunit.InlineDataAttribute>().Select(a => a.Data).ToList();
                    if (cases.Count == 0) cases.Add([]);
                    foreach (var args in cases)
                    {
                        try
                        {
                            method.Invoke(Activator.CreateInstance(type), args);
                            passed++;
                        }
                        catch (TargetInvocationException ex)
                        {
                            failed++;
                            Console.WriteLine($"FAIL {type.Name}.{method.Name}: {ex.InnerException?.Message}");
                        }
                    }
                }
            Console.WriteLine($"{passed} passed, {failed} failed");
            return failed == 0 ? 0 : 1;
        }
    }
}
