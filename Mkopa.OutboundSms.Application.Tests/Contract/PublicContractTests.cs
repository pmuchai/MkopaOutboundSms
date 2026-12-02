using Mkopa.OutboundSms.Contracts.Commands;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Mkopa.OutboundSms.Application.Tests.Contract
{
    /// <summary>
    /// Pins the public contract that calling services compile against and deserialize, so no change to it, however it
    /// was written, reaches them without a reviewed diff of the approved file.
    /// </summary>
    public sealed class PublicContractTests
    {
        private const string ApprovedFile = "PublicContract.approved.txt";
        private const string ReceivedFile = "PublicContract.received.txt";

        [Fact]
        public void PublicContract_MatchesApprovedSnapshot()
        {
            var approved = File.ReadAllLines(GetSourcePath(ApprovedFile));
            var received = Describe(typeof(SendSms).Assembly);

            if (approved.SequenceEqual(received))
            {
                File.Delete(GetSourcePath(ReceivedFile));
                return;
            }

            File.WriteAllLines(GetSourcePath(ReceivedFile), received);
            Assert.Fail(
                $"The public contract changed; see {ReceivedFile}. Removed lines break callers. Added lines are safe " +
                "only if existing callers can ignore them. If the change is intended, replace the approved file with " +
                $"the received one and update the caller docs.{Environment.NewLine}" +
                $"Removed:{Format(approved.Except(received))}{Environment.NewLine}" +
                $"Added:{Format(received.Except(approved))}");
        }

        // One self-contained line per type and member, so a diff shows exactly what callers would see change.
        private static string[] Describe(Assembly contracts)
        {
            var nullability = new NullabilityInfoContext();
            var lines = new List<string>();

            foreach (var type in contracts.GetExportedTypes().OrderBy(type => type.FullName, StringComparer.Ordinal))
            {
                if (type.IsEnum)
                {
                    lines.Add($"enum {type.FullName} : {TypeName(Enum.GetUnderlyingType(type))}");
                    lines.AddRange(Enum.GetNames(type).Select(name =>
                        $"  {type.Name}.{name} = {Convert.ToInt64(Enum.Parse(type, name))}"));
                    continue;
                }

                lines.Add($"{Kind(type)} {type.FullName}");
                const BindingFlags declared =
                    BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

                lines.AddRange(type.GetConstructors()
                    .Select(constructor => $"  {type.Name}({Parameters(constructor)})")
                    .Order(StringComparer.Ordinal));
                lines.AddRange(type.GetFields(declared)
                    .Select(field => field.IsLiteral
                        ? $"  const {TypeName(field.FieldType)} {type.Name}.{field.Name} = \"{field.GetRawConstantValue()}\""
                        : $"  field {TypeName(field.FieldType)} {type.Name}.{field.Name}")
                    .Order(StringComparer.Ordinal));
                lines.AddRange(type.GetProperties(declared)
                    .Select(property => $"  {Property(type, property, nullability)}")
                    .Order(StringComparer.Ordinal));
                lines.AddRange(type.GetMethods(declared)
                    .Where(method => !method.IsSpecialName)
                    .Select(method => $"  method {TypeName(method.ReturnType)} {type.Name}.{method.Name}({Parameters(method)})")
                    .Order(StringComparer.Ordinal));
            }

            return [.. lines];
        }

        private static string Property(Type type, PropertyInfo property, NullabilityInfoContext nullability)
        {
            var required = property.IsDefined(typeof(RequiredMemberAttribute)) ? "required " : string.Empty;
            var nullable = !property.PropertyType.IsValueType
                && nullability.Create(property).ReadState == NullabilityState.Nullable ? "?" : string.Empty;
            var getter = property.GetMethod is { IsPublic: true } ? " get;" : string.Empty;
            var setter = property.SetMethod switch
            {
                null or { IsPublic: false } => string.Empty,
                var set when set.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit)) => " init;",
                _ => " set;"
            };

            return $"{required}{TypeName(property.PropertyType)}{nullable} {type.Name}.{property.Name} {{{getter}{setter} }}";
        }

        private static string Kind(Type type) => type switch
        {
            { IsInterface: true } => "interface",
            { IsValueType: true } => "struct",
            { IsAbstract: true, IsSealed: true } => "static class",
            { IsSealed: true } => "sealed class",
            _ => "class"
        };

        private static string Parameters(MethodBase method) =>
            string.Join(", ", method.GetParameters().Select(parameter => $"{TypeName(parameter.ParameterType)} {parameter.Name}"));

        private static string TypeName(Type type) => Nullable.GetUnderlyingType(type) is { } underlying
            ? $"{TypeName(underlying)}?"
            : type.IsEnum ? type.Name : Type.GetTypeCode(type) switch
            {
                TypeCode.String => "string",
                TypeCode.Int32 => "int",
                TypeCode.Int64 => "long",
                TypeCode.Boolean => "bool",
                _ => type == typeof(void) ? "void" : type.Name
            };

        private static string Format(IEnumerable<string> lines) =>
            string.Concat(lines.Select(line => $"{Environment.NewLine}  {line.Trim()}"));

        private static string GetSourcePath(string fileName, [CallerFilePath] string sourceFile = "") =>
            Path.Combine(Path.GetDirectoryName(sourceFile)!, fileName);
    }
}
