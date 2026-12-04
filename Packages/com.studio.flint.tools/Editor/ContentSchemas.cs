using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Flint.Core;
using Flint.Core3D;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Flint.Tools
{
    /// <summary>
    /// Implement this in a game's editor assembly to tell the content compiler and Flint Studio which components the
    /// game's scenes may use. It needs a parameterless constructor.
    /// </summary>
    public interface IContentSchema
    {
        /// <summary>Adds the game's components, for example <c>schema.Add&lt;Health&gt;("game.health")</c>.</summary>
        void Register(ComponentSchema schema);
    }

    /// <summary>The component schema of the project.</summary>
    public static class ContentSchemas
    {
        /// <summary>The standard and 3D components and those of every <see cref="IContentSchema"/> of the project.</summary>
        public static ComponentSchema Create() => Create(Providers());

        /// <summary>The providers of the project, in name order. Those of test assemblies are not part of it.</summary>
        public static IReadOnlyList<Type> Providers()
        {
#if UNITY_EDITOR
            return Order(TypeCache.GetTypesDerivedFrom<IContentSchema>());
#else
            return ProvidersIn(ProjectAssemblies.Loaded);
#endif
        }

        /// <summary>The providers that <paramref name="assemblies"/> define, as <see cref="Providers"/> lists them.</summary>
        internal static IReadOnlyList<Type> ProvidersIn(IEnumerable<Assembly> assemblies) =>
            Order(assemblies.SelectMany(Types).Where(typeof(IContentSchema).IsAssignableFrom));

        private static IReadOnlyList<Type> Order(IEnumerable<Type> types) => types
            .Where(type => !type.IsAbstract && !type.IsInterface && !BelongsToTests(type.Assembly))
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
            .ToArray();

        // An assembly that needs something that is not here still gives the types that load.
        private static IEnumerable<Type> Types(Assembly assembly)
        {
            try
            {
                return assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException exception)
            {
                return exception.Types.Where(type => type != null);
            }
        }

        internal static ComponentSchema Create(IEnumerable<Type> providers)
        {
            var schema = ComponentSchema.CreateStandard().Add3D();
            foreach (var type in providers)
            {
                if (type.IsAbstract) continue;
                try
                {
                    ((IContentSchema)Activator.CreateInstance(type, true)).Register(schema);
                }
                catch (Exception exception)
                {
                    throw new FlintAssetException($"The content schema {type.FullName} failed: {exception.Message}", exception);
                }
            }

            return schema;
        }

        private static bool BelongsToTests(Assembly assembly) =>
            assembly.GetReferencedAssemblies().Any(reference => reference.Name == "nunit.framework");
    }
}
