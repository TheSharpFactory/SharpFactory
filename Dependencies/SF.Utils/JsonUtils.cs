#region Usings
using System.Text.Json;
using SF.Models;
#endregion

namespace SF.Utils;

internal static class JsonUtils
{
    //always through the source-generated context: the apps run with reflection-based serialization disabled
    public static string Serialize(ModelContainer modelContainer)
    {
        return JsonSerializer.Serialize(modelContainer, ModelJsonContext.Default.ModelContainer);
    }
    public static string Serialize(Model model)
    {
        return JsonSerializer.Serialize(model, ModelJsonContext.Default.Model);
    }
    public static ModelContainer DeserializeModelContainer(string jsonContent)
    {
        return JsonSerializer.Deserialize(jsonContent, ModelJsonContext.Default.ModelContainer);
    }
}
