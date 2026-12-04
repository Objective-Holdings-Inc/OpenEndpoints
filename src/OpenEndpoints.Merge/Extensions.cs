using System.Reflection;

namespace OpenApiBuilder;

public static class OpenApiBuilderExtensions
{
    public static bool ArePropertiesEqual<T>(this T obj1, T obj2)
    {
        if (ReferenceEquals(obj1, obj2))
        {
            return true; // Same reference or both null
        }

        if (obj1 is null || obj2 is null)
        {
            return false; // One is null, the other is not
        }

        var properties = typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance);

        foreach (var property in properties)
        {
            var value1 = property.GetValue(obj1);
            var value2 = property.GetValue(obj2);

            // Handle nullable types properly
            if (value1 is null && value2 is null)
            {
                continue;
            }

            if (value1 is null || value2 is null)
            {
                return false;
            }

            if (!Equals(value1, value2))
            {
                return false;
            }
        }

        return true;
    }
}
