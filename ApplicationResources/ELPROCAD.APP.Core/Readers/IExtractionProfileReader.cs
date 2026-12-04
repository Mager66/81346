using ELPROCAD.APP.Core.Readers.Model;
using System.ComponentModel.Design;

namespace ELPROCAD.APP.Core.Readers
{
	public interface IExtractionProfileReader
	{
		ExtractionProfile ReadProfile(string json, string drawStandard);
	}	
}
