using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace NzbDrone.Core.Datastore
{
    public static class PostgresCollectionParameter
    {
        // Npgsql can only write arrays or IList<T> for a collection parameter (not HashSet<T> or
        // lazy sequences), and enums are stored as their underlying integer, so materialize every
        // collection to an array of the underlying type. All parameter paths go through
        // WhereBuilderPostgres.AddParameter.
        public static object Normalize(object value)
        {
            if (value == null || value is string || value is byte[] || value is not IEnumerable source)
            {
                return value;
            }

            var elementType = value.GetType().GetInterfaces()
                .Concat(new[] { value.GetType() })
                .Where(t => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IEnumerable<>))
                .Select(t => t.GetGenericArguments()[0])
                .FirstOrDefault();

            if (elementType == null)
            {
                return value;
            }

            var targetType = elementType.IsEnum ? Enum.GetUnderlyingType(elementType) : elementType;
            var items = source.Cast<object>().ToList();
            var array = Array.CreateInstance(targetType, items.Count);

            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                array.SetValue(elementType.IsEnum && item != null ? Convert.ChangeType(item, targetType) : item, i);
            }

            return array;
        }
    }
}
