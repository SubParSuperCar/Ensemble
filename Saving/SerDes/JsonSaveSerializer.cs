using System.Text.Json;

namespace EnsembleRoot.Saving.SerDes;

public sealed class JsonSaveSerializer : ISaveSerializer
{
	public void Serialize(Stream stream, CreationSaveData data) =>
		JsonSerializer.Serialize(stream, data, SaveJsonContext.Default.CreationSaveData);

	public CreationSaveData Deserialize(Stream stream)
	{
		CreationSaveData? data;

		try
		{
			data = JsonSerializer.Deserialize(stream, SaveJsonContext.Default.CreationSaveData);
		}
		catch (JsonException exception)
		{
			throw new InvalidDataException("Save data is malformed.", exception);
		}

		if (data is null)
			throw new InvalidDataException("Failed to deserialize save data.");

		SaveValidation.Validate(data);
		return data;
	}
}
