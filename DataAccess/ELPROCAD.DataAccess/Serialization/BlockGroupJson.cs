using System.Runtime.Serialization.Json;
using System.Text;

namespace ELPROCAD.DataAccess.Serialization
{
	/// <summary>Reads and writes the group catalogue without a CAD or Excel dependency.</summary>
	internal static class BlockGroupJson
	{
		internal static T Read<T>(Stream stream) =>
			(T)(CreateSerializer<T>().ReadObject(stream)
				?? throw new InvalidOperationException("The block group JSON contains no value."));

		internal static T Read<T>(string json)
		{
			using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
			return Read<T>(stream);
		}

		internal static string Write<T>(T value)
		{
			using var stream = new MemoryStream();
			CreateSerializer<T>().WriteObject(stream, value);
			return Encoding.UTF8.GetString(stream.ToArray());
		}

		private static DataContractJsonSerializer CreateSerializer<T>() =>
			new(typeof(T), new DataContractJsonSerializerSettings
			{
				UseSimpleDictionaryFormat = true
			});
	}
}
