using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using DataContainer;

namespace DataContainer.Generated
{
    public interface IDefinitionDeserializer
    {
        IEnumerable<T> Deserialize<T>(string json) where T : DefinitionBase, new();
    }
    public partial class DefinitionLoader
    {
        public static void Load(string path, IDefinitionDeserializer deserializer)
        {
            DefinitionContainer<StringDefinition>.Load(path, "String.json", deserializer);
        }
        public static void Load(Func<string, string> funcLoadJson, IDefinitionDeserializer deserializer)
        {
            DefinitionContainer<StringDefinition>.Load("String.json", funcLoadJson, deserializer);
        }
        public static void InitializeDefinitions()
        {
            DefinitionContainer<StringDefinition>.LinkDefinitionReferences();

            DefinitionContainer<StringDefinition>.Combine();
        }
    }
}
