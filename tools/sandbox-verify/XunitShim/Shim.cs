// SANDBOX ONLY - minimal xUnit-compatible API surface (subset used by this repository's tests) and runner.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

namespace Xunit
{
    [AttributeUsage(AttributeTargets.Method)]
    public class FactAttribute : Attribute { public string Skip { get; set; } }

    [AttributeUsage(AttributeTargets.Method)]
    public class TheoryAttribute : FactAttribute { }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class InlineDataAttribute : Attribute
    {
        public object[] Data { get; }
        public InlineDataAttribute(params object[] data) { Data = data ?? new object[] { null }; }
    }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class MemberDataAttribute : Attribute
    {
        public string MemberName { get; }
        public MemberDataAttribute(string memberName) { MemberName = memberName; }
    }

    public class XunitException : Exception { public XunitException(string m) : base(m) { } }

    public static class Assert
    {
        private static string Fmt(object o) => o == null ? "null" : (o is string s ? "\"" + s + "\"" : Convert.ToString(o, CultureInfo.InvariantCulture));

        public static void True(bool condition, string message = null) { if (!condition) throw new XunitException(message ?? "Assert.True() Failure"); }
        public static void False(bool condition, string message = null) { if (condition) throw new XunitException(message ?? "Assert.False() Failure"); }
        public static void Null(object o) { if (o != null) throw new XunitException("Assert.Null() Failure: " + Fmt(o)); }
        public static void NotNull(object o) { if (o == null) throw new XunitException("Assert.NotNull() Failure"); }
        public static void Same(object a, object b) { if (!ReferenceEquals(a, b)) throw new XunitException("Assert.Same() Failure"); }
        public static void NotSame(object a, object b) { if (ReferenceEquals(a, b)) throw new XunitException("Assert.NotSame() Failure"); }

        public static void Equal(string expected, string actual)
        {
            if (!string.Equals(expected, actual, StringComparison.Ordinal))
                throw new XunitException("Assert.Equal() Failure\nExpected: " + Fmt(expected) + "\nActual:   " + Fmt(actual));
        }

        public static void Equal<T>(T expected, T actual)
        {
            // real xUnit compares collections structurally even through this overload (e.g. int[] vs int[])
            if (expected is System.Collections.IEnumerable ee && actual is System.Collections.IEnumerable aa && !(expected is string))
            {
                var el = ee.Cast<object>().ToList(); var al = aa.Cast<object>().ToList();
                if (el.Count == al.Count && el.Zip(al, (x, y) => Equals(x, y)).All(b => b)) return;
                throw new XunitException("Assert.Equal() Failure\nExpected: [" + string.Join(", ", el.Select(x => Fmt(x))) + "]\nActual:   [" + string.Join(", ", al.Select(x => Fmt(x))) + "]");
            }
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new XunitException("Assert.Equal() Failure\nExpected: " + Fmt(expected) + "\nActual:   " + Fmt(actual));
        }

        public static void Equal<T>(IEnumerable<T> expected, IEnumerable<T> actual)
        {
            var e = expected?.ToList(); var a = actual?.ToList();
            if (e == null || a == null) { if (e != a) throw new XunitException("Assert.Equal() Failure: null sequence"); return; }
            if (e.Count != a.Count || !e.SequenceEqual(a))
                throw new XunitException("Assert.Equal() Failure\nExpected: [" + string.Join(", ", e.Select(x => Fmt(x))) + "]\nActual:   [" + string.Join(", ", a.Select(x => Fmt(x))) + "]");
        }

        public static void Equal(decimal expected, decimal actual, int precision)
        {
            if (Math.Round(expected, precision) != Math.Round(actual, precision))
                throw new XunitException("Assert.Equal() Failure (precision " + precision + ")\nExpected: " + Fmt(expected) + "\nActual:   " + Fmt(actual));
        }

        public static void Equal(double expected, double actual, int precision)
        {
            if (Math.Round(expected, precision) != Math.Round(actual, precision))
                throw new XunitException("Assert.Equal() Failure (precision " + precision + ")\nExpected: " + Fmt(expected) + "\nActual:   " + Fmt(actual));
        }

        public static void NotEqual<T>(T expected, T actual)
        {
            if (EqualityComparer<T>.Default.Equals(expected, actual)) throw new XunitException("Assert.NotEqual() Failure: " + Fmt(actual));
        }

        public static void InRange<T>(T actual, T low, T high) where T : IComparable
        {
            if (actual.CompareTo(low) < 0 || actual.CompareTo(high) > 0)
                throw new XunitException("Assert.InRange() Failure\nRange:  (" + Fmt(low) + " - " + Fmt(high) + ")\nActual: " + Fmt(actual));
        }

        public static void Contains(string expectedSubstring, string actualString)
        {
            if (actualString == null || actualString.IndexOf(expectedSubstring, StringComparison.Ordinal) < 0)
                throw new XunitException("Assert.Contains() Failure\nNot found: " + Fmt(expectedSubstring) + "\nIn value:  " + Fmt(actualString));
        }

        public static void DoesNotContain(string unexpected, string actualString)
        {
            if (actualString != null && actualString.IndexOf(unexpected, StringComparison.Ordinal) >= 0)
                throw new XunitException("Assert.DoesNotContain() Failure\nFound: " + Fmt(unexpected) + "\nIn value: " + Fmt(actualString));
        }

        public static void Contains<T>(T expected, IEnumerable<T> collection)
        {
            if (!collection.Contains(expected)) throw new XunitException("Assert.Contains() Failure: " + Fmt(expected) + " not found");
        }

        public static void DoesNotContain<T>(T unexpected, IEnumerable<T> collection)
        {
            if (collection.Contains(unexpected)) throw new XunitException("Assert.DoesNotContain() Failure: " + Fmt(unexpected) + " found");
        }

        public static void DoesNotContain<T>(IEnumerable<T> collection, Predicate<T> filter)
        {
            if (collection.Any(x => filter(x))) throw new XunitException("Assert.DoesNotContain() Failure: a matching item was found");
        }

        public static void Contains<T>(IEnumerable<T> collection, Predicate<T> filter)
        {
            if (!collection.Any(x => filter(x))) throw new XunitException("Assert.Contains() Failure: no match");
        }

        public static void StartsWith(string expectedStart, string actual)
        {
            if (actual == null || !actual.StartsWith(expectedStart, StringComparison.Ordinal))
                throw new XunitException("Assert.StartsWith() Failure\nExpected start: " + Fmt(expectedStart) + "\nActual:         " + Fmt(actual));
        }

        public static void EndsWith(string expectedEnd, string actual)
        {
            if (actual == null || !actual.EndsWith(expectedEnd, StringComparison.Ordinal))
                throw new XunitException("Assert.EndsWith() Failure\nExpected end: " + Fmt(expectedEnd) + "\nActual:       " + Fmt(actual));
        }

        public static void Empty(IEnumerable collection)
        {
            if (collection.Cast<object>().Any()) throw new XunitException("Assert.Empty() Failure: collection not empty");
        }

        public static void NotEmpty(IEnumerable collection)
        {
            if (!collection.Cast<object>().Any()) throw new XunitException("Assert.NotEmpty() Failure: collection is empty");
        }

        public static void Single(IEnumerable collection)
        {
            if (collection.Cast<object>().Count() != 1) throw new XunitException("Assert.Single() Failure: count != 1");
        }

        public static T Single<T>(IEnumerable<T> collection)
        {
            var items = new List<T>(collection);
            if (items.Count != 1) throw new XunitException("Assert.Single() Failure: " + items.Count + " items");
            return items[0];
        }
        public static void All<T>(IEnumerable<T> collection, Action<T> action) { foreach (var item in collection) action(item); }
        public static T IsType<T>(object o)
        {
            if (o == null || o.GetType() != typeof(T)) throw new XunitException("Assert.IsType() Failure: " + (o?.GetType().FullName ?? "null") + " is not " + typeof(T).FullName);
            return (T)o;
        }

        public static T Throws<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (Exception ex)
            {
                if (ex.GetType() == typeof(T)) return (T)ex;
                throw new XunitException("Assert.Throws() Failure\nExpected: " + typeof(T).FullName + "\nActual:   " + ex.GetType().FullName + ": " + ex.Message);
            }
            throw new XunitException("Assert.Throws() Failure: no exception, expected " + typeof(T).FullName);
        }

        public static T ThrowsAny<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (Exception ex)
            {
                if (ex is T t) return t;
                throw new XunitException("Assert.ThrowsAny() Failure\nExpected: " + typeof(T).FullName + "\nActual:   " + ex.GetType().FullName);
            }
            throw new XunitException("Assert.ThrowsAny() Failure: no exception");
        }

        public static async Task<T> ThrowsAnyAsync<T>(Func<Task> func) where T : Exception
        {
            try { await func().ConfigureAwait(false); }
            catch (Exception ex)
            {
                if (ex is T t) return t;
                throw new XunitException("Assert.ThrowsAnyAsync() Failure\nExpected: " + typeof(T).FullName + "\nActual:   " + ex.GetType().FullName + ": " + ex.Message);
            }
            throw new XunitException("Assert.ThrowsAnyAsync() Failure: no exception");
        }

        public static async Task<T> ThrowsAsync<T>(Func<Task> func) where T : Exception
        {
            try { await func().ConfigureAwait(false); }
            catch (Exception ex)
            {
                if (ex.GetType() == typeof(T)) return (T)ex;
                throw new XunitException("Assert.ThrowsAsync() Failure\nExpected: " + typeof(T).FullName + "\nActual:   " + ex.GetType().FullName + ": " + ex.Message);
            }
            throw new XunitException("Assert.ThrowsAsync() Failure: no exception");
        }

        public static void Fail(string message) { throw new XunitException(message); }
    }

    internal static class ShimRunner
    {
        private static int Main(string[] args)
        {
            if (args.Length < 1) { Console.Error.WriteLine("usage: XunitShim.exe <tests.dll> [filter-substring]"); return 2; }
            string path = Path.GetFullPath(args[0]);
            string filter = args.Length > 1 ? args[1] : null;
            Directory.SetCurrentDirectory(Path.GetDirectoryName(path));
            var asm = Assembly.LoadFrom(path);

            int passed = 0, failed = 0, skipped = 0;
            var failures = new List<string>();

            foreach (var type in asm.GetTypes().Where(t => t.IsClass && !t.IsAbstract && t.IsPublic).OrderBy(t => t.FullName))
            {
                var methods = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                                  .Where(m => m.GetCustomAttributes(true).Any(a => a is FactAttribute)).OrderBy(m => m.Name).ToList();
                if (methods.Count == 0) continue;

                foreach (var m in methods)
                {
                    var fact = (FactAttribute)m.GetCustomAttributes(true).First(a => a is FactAttribute);
                    var cases = new List<object[]>();
                    if (fact is TheoryAttribute)
                    {
                        foreach (var a in m.GetCustomAttributes(typeof(InlineDataAttribute), true).Cast<InlineDataAttribute>()) cases.Add(a.Data);
                        foreach (var a in m.GetCustomAttributes(typeof(MemberDataAttribute), true).Cast<MemberDataAttribute>())
                        {
                            var member = type.GetMember(a.MemberName, BindingFlags.Public | BindingFlags.Static | BindingFlags.NonPublic).First();
                            object val = member is PropertyInfo pi ? pi.GetValue(null) : (member is FieldInfo fi ? fi.GetValue(null) : ((MethodInfo)member).Invoke(null, null));
                            foreach (var row in (IEnumerable)val) cases.Add((object[])row);
                        }
                    }
                    else cases.Add(new object[0]);

                    foreach (var data in cases)
                    {
                        string name = type.Name + "." + m.Name + (data.Length > 0 ? "(" + string.Join(", ", data.Select(d => d == null ? "null" : Convert.ToString(d, CultureInfo.InvariantCulture))) + ")" : "");
                        if (filter != null && name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        if (!string.IsNullOrEmpty(fact.Skip)) { skipped++; Console.WriteLine("SKIP  " + name + "  (" + fact.Skip + ")"); continue; }
                        object instance = null;
                        try
                        {
                            instance = Activator.CreateInstance(type);
                            var ps = m.GetParameters();
                            object[] callArgs = data.Select((d, i) => i < ps.Length ? ConvertArg(d, ps[i].ParameterType) : d).ToArray();
                            object result = m.Invoke(instance, callArgs);
                            if (result is Task t) t.GetAwaiter().GetResult();
                            passed++;
                            Console.WriteLine("PASS  " + name);
                        }
                        catch (Exception ex)
                        {
                            while (ex is TargetInvocationException tie && tie.InnerException != null) ex = tie.InnerException;
                            failed++;
                            Console.WriteLine("FAIL  " + name);
                            failures.Add(name + "\n      " + ex.GetType().Name + ": " + ex.Message.Replace("\n", "\n      ") + (ex is XunitException ? "" : "\n      " + ex.StackTrace));
                        }
                        finally { (instance as IDisposable)?.Dispose(); }
                    }
                }
            }

            Console.WriteLine();
            foreach (var f in failures) Console.WriteLine("FAILED: " + f + "\n");
            Console.WriteLine("Total: " + (passed + failed + skipped) + "  Passed: " + passed + "  Failed: " + failed + "  Skipped: " + skipped);
            return failed == 0 ? 0 : 1;
        }

        private static object ConvertArg(object value, Type target)
        {
            if (value == null) return null;
            if (target.IsInstanceOfType(value)) return value;
            var underlying = Nullable.GetUnderlyingType(target) ?? target;
            if (underlying.IsEnum) return Enum.ToObject(underlying, value);
            return Convert.ChangeType(value, underlying, CultureInfo.InvariantCulture);
        }
    }
}
