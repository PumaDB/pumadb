using System.Reflection;
using System.Text.Json;

namespace PumaDB.ProviderReference;

/// <summary>Captures the visible CLR contract without depending on source formatting.</summary>
public static class ApiContract
{
    private const BindingFlags Declared = BindingFlags.DeclaredOnly | BindingFlags.Public
        | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    public static SortedDictionary<string, string> Capture(Assembly assembly, string providerNamespace)
    {
        var result = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var nullable = new NullabilityInfoContext();
        string TypeName(Type type)
        {
            if (type.IsByRef) return TypeName(type.GetElementType()!) + "&";
            if (type.IsArray) return TypeName(type.GetElementType()!) + "[" + new string(',', type.GetArrayRank() - 1) + "]";
            if (type.IsGenericParameter) return "!" + type.GenericParameterPosition;
            if (type.IsGenericType)
                return (type.GetGenericTypeDefinition().FullName ?? type.Name).Split('`')[0]
                    .Replace(providerNamespace + ".", "Provider.", StringComparison.Ordinal)
                    + "<" + string.Join(",", type.GetGenericArguments().Select(TypeName)) + ">";
            return (type.FullName ?? type.Name).Replace(providerNamespace + ".", "Provider.", StringComparison.Ordinal);
        }
        string Nulls(NullabilityInfo value) => value.ReadState + "/" + value.WriteState
            + (value.ElementType is null ? "" : "[" + Nulls(value.ElementType) + "]")
            + (value.GenericTypeArguments.Length == 0 ? "" : "<" + string.Join(",", value.GenericTypeArguments.Select(Nulls)) + ">");
        string Attributes(IEnumerable<CustomAttributeData> values) => string.Join(";", values
            .Where(a => a.AttributeType.Name is not ("NullableAttribute" or "NullableContextAttribute" or "RefSafetyRulesAttribute")
                && a.AttributeType.Name != "DebuggerStepThroughAttribute")
            .Select(a => a.ToString().Replace(providerNamespace + ".", "Provider.", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal));
        string Parameter(ParameterInfo p) => TypeName(p.ParameterType) + " " + p.Name
            + " [" + p.Attributes + ";" + Nulls(nullable.Create(p)) + ";" + Attributes(p.CustomAttributes) + "]"
            + (p.HasDefaultValue ? "=" + JsonSerializer.Serialize(p.DefaultValue) : "");
        string Method(MethodBase m) => m.Attributes + " [" + Attributes(m.CustomAttributes) + "] ("
            + string.Join(",", m.GetParameters().Select(Parameter)) + ")"
            + (m is MethodInfo info ? " -> " + TypeName(info.ReturnType) + " " + Nulls(nullable.Create(info.ReturnParameter))
                + " [" + Attributes(info.ReturnParameter.CustomAttributes) + "]" : "")
            + (m.IsGenericMethodDefinition ? " where " + string.Join(";", m.GetGenericArguments().Select(a =>
                a.GenericParameterPosition + ":" + a.GenericParameterAttributes + ":"
                + string.Join(",", a.GetGenericParameterConstraints().Select(TypeName)) + "[" + Attributes(a.CustomAttributes) + "]")) : "");
        static bool Visible(MethodBase method) => method.IsPublic || method.IsFamily || method.IsFamilyOrAssembly;
        foreach (var type in assembly.GetExportedTypes().Where(t => t.Namespace == providerNamespace).OrderBy(t => t.FullName))
        {
            string name = TypeName(type);
            result.Add(name, type.Attributes + " : " + (type.BaseType is null ? "" : TypeName(type.BaseType))
                + " interfaces=" + string.Join(",", type.GetInterfaces().Select(TypeName).Order(StringComparer.Ordinal))
                + " [" + Attributes(type.CustomAttributes) + "]");
            foreach (var field in type.GetFields(Declared).Where(f => f.IsPublic || f.IsFamily || f.IsFamilyOrAssembly))
                result.Add(name + "::" + field.Name, field.Attributes + " " + TypeName(field.FieldType)
                    + (field.IsLiteral ? "=" + JsonSerializer.Serialize(field.GetRawConstantValue()) : "")
                    + " " + Nulls(nullable.Create(field)) + " [" + Attributes(field.CustomAttributes) + "]");
            foreach (var method in type.GetMethods(Declared).Cast<MethodBase>().Concat(type.GetConstructors(Declared)).Where(Visible))
            {
                string key = name + "::" + method.Name + (method.IsGenericMethod ? "`" + method.GetGenericArguments().Length : "")
                    + "(" + string.Join(",", method.GetParameters().Select(p => TypeName(p.ParameterType))) + ")";
                result.Add(key, Method(method));
            }
            foreach (var property in type.GetProperties(Declared).Where(p => p.GetAccessors(true).Any(Visible)))
                result.Add(name + "::property " + property.Name + "(" + string.Join(",", property.GetIndexParameters().Select(p => TypeName(p.ParameterType))) + ")",
                    TypeName(property.PropertyType) + " " + Nulls(nullable.Create(property)) + " [" + Attributes(property.CustomAttributes) + "]");
            foreach (var item in type.GetEvents(Declared).Where(e => e.AddMethod is not null && Visible(e.AddMethod)))
                result.Add(name + "::event " + item.Name, TypeName(item.EventHandlerType!) + " [" + Attributes(item.CustomAttributes) + "]");
        }
        return result;
    }
}
