using System.Text.Json;
using DataContainer.Generated;

namespace Baton.Localization
{
    internal class DefinitionDataLoader : IDefinitionDeserializer
    {
        internal static void Load()
        {
            DefinitionLoader.Load(ReadJson, new DefinitionDataLoader());
            DefinitionLoader.InitializeDefinitions();
        }

        public IEnumerable<T> Deserialize<T>(string json) where T : DefinitionBase, new()
        {
            return JsonSerializer.Deserialize<List<T>>(json);
        }

        private static string ReadJson(string fileName)
        {
            using var stream = typeof(DefinitionDataLoader).Assembly.GetManifestResourceStream($"Baton.Datas.{fileName}");
            using StreamReader reader = new(stream);
            return reader.ReadToEnd();
        }
    }
}
