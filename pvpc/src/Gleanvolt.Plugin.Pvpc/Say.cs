using Gleanvolt.Plugin.Pvpc.Resources;

namespace Gleanvolt.Plugin.Pvpc;

/// <summary>A text from <c>Resources/PageText</c> in both languages, for a status Gleanvolt words and the page alike.</summary>
internal static class Say
{
    public static Words Of(string key) => Words.From(PageText.ResourceManager, key);
}
