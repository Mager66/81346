using ELPROCAD.DataAccess.Contracts.MDBX.Fields;
using ELPROCAD.DataAccess.Models.MDBX.Fields;
using ELPROCAD.DataAccess.Repositories.MDBX.Aspects;
using ELPROCAD.DataAccess.Repositories.MDBX.Connections;
using ELPROCAD.DataAccess.Repositories.MDBX.Documents;
using ELPROCAD.DataAccess.Repositories.MDBX.Fields;
using ELPROCAD.DataAccess.Repositories.MDBX.Objects;

namespace ELPROCAD.DataAccess.Repositories.MDBX
{
	internal sealed class MdbxRepository : IMdbxRepository
	{
		internal MdbxRepository(
			IDocumentRepository document, 
			ISheetRepository sheet, 
			ICadDocumentSpaceRepository spaceRepository, 
			IDocumentPropertiesRepository documentProperties, 
			ICadDocumentCustomPropertyRepository cadDocumentCustom, 
			ILocationRepository location,
			IFunctionRepository function,
			IProductRepository product,
			IEngineeringObjectRepository engineeringObject,
			ICadSymbolLinkRepository cadSymbolLink,
			IConnectionAnalysisRepository connectionAnalysis,
			IEngineeringObjectFieldValueRepository engineeringObjectFieldValue)
		{
			Document = document ?? throw new ArgumentNullException(nameof(document));
			Sheet = sheet ?? throw new ArgumentNullException(nameof(sheet));
			CadDocumentSpace = spaceRepository ?? throw new ArgumentNullException(nameof(spaceRepository));
			DocumentProperties = documentProperties ?? throw new ArgumentNullException(nameof(documentProperties));
			CadDocumentCustomProperty = cadDocumentCustom ?? throw new ArgumentNullException(nameof(cadDocumentCustom));
			Location = location ?? throw new ArgumentNullException(nameof(location));
			Function = function ?? throw new ArgumentNullException(nameof(function));
			Product = product ?? throw new ArgumentNullException(nameof(product));
			EngineeringObject = engineeringObject ?? throw new ArgumentNullException(nameof(engineeringObject));
			CadSymbolLink = cadSymbolLink ?? throw new ArgumentNullException(nameof(cadSymbolLink));
			ConnectionAnalysis = connectionAnalysis ?? throw new ArgumentNullException(nameof(connectionAnalysis));
			EngineeringObjectFieldValue = engineeringObjectFieldValue ?? throw new ArgumentNullException(nameof(engineeringObjectFieldValue));
		}

		public IDocumentRepository Document { get; }

		public ISheetRepository Sheet { get; }

		public ICadDocumentSpaceRepository CadDocumentSpace { get; }

		public IDocumentPropertiesRepository DocumentProperties { get; }

		public ICadDocumentCustomPropertyRepository CadDocumentCustomProperty { get; }

		public ILocationRepository Location { get; }

		public IFunctionRepository Function { get; }

		public IProductRepository Product { get; }

		public IEngineeringObjectRepository EngineeringObject { get; }

		public ICadSymbolLinkRepository CadSymbolLink { get; }

		public IConnectionAnalysisRepository ConnectionAnalysis { get; }

		public IEngineeringObjectFieldValueRepository EngineeringObjectFieldValue { get; }
	}

}
