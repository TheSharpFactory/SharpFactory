#region Usings
using System.Text.Json.Serialization;
using SF.Models;
#endregion

namespace SF.Utils;

/// <summary>
/// The model file (.edmj) for System.Text.Json: source-generated metadata for every model class, so the file is read and
/// written without reflection. Reading fills the collections the model classes already create (populate), defaults and
/// read-only properties are not written, and the file is written on one line.
/// </summary>
[JsonSourceGenerationOptions(PreferredObjectCreationHandling = JsonObjectCreationHandling.Populate, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault, IgnoreReadOnlyProperties = true)]
[JsonSerializable(typeof(ModelContainer))]
[JsonSerializable(typeof(CommonSettings))]
[JsonSerializable(typeof(CommonLayers))]
[JsonSerializable(typeof(LayerInfo))]
[JsonSerializable(typeof(ModelCollection))]
[JsonSerializable(typeof(Model))]
[JsonSerializable(typeof(ModelLayers))]
[JsonSerializable(typeof(ConnectionInfo))]
[JsonSerializable(typeof(CategoryCollection))]
[JsonSerializable(typeof(Category))]
[JsonSerializable(typeof(SchemaCollection))]
[JsonSerializable(typeof(Schema))]
[JsonSerializable(typeof(EntityCollection))]
[JsonSerializable(typeof(Entity))]
[JsonSerializable(typeof(PropertyCollection))]
[JsonSerializable(typeof(Property))]
[JsonSerializable(typeof(NavPropertyCollection))]
[JsonSerializable(typeof(NavProperty))]
[JsonSerializable(typeof(KeyCollection))]
[JsonSerializable(typeof(Key))]
[JsonSerializable(typeof(KeyPropertyCollection))]
[JsonSerializable(typeof(KeyProperty))]
[JsonSerializable(typeof(FKeyCollection))]
[JsonSerializable(typeof(FKey))]
[JsonSerializable(typeof(FKeyPartCollection))]
[JsonSerializable(typeof(FKeyPart))]
[JsonSerializable(typeof(StoredProcCollection))]
[JsonSerializable(typeof(StoredProc))]
[JsonSerializable(typeof(FunctionCollection))]
[JsonSerializable(typeof(Function))]
[JsonSerializable(typeof(SequenceCollection))]
[JsonSerializable(typeof(Sequence))]
public sealed partial class ModelJsonContext : JsonSerializerContext
{
}
