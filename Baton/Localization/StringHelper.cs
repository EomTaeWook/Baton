using System.Globalization;
using DataContainer.Generated;

namespace Baton.Localization
{
    // 화면 문구의 원본은 Design/Excel/String.xlsx다.
    internal static class StringHelper
    {
        internal static string GetString(string name)
        {
            var definition = DefinitionContainer<StringDefinition>.Find(name);
            if (definition.Invalid() == true)
            {
                throw new InvalidOperationException($"화면 문구가 없습니다. Name: {name}");
            }
            return definition.Kor;
        }

        internal static string Format(string name, params object[] arguments)
        {
            return string.Format(CultureInfo.CurrentCulture, GetString(name), arguments);
        }
    }
}
