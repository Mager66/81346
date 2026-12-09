using ELPROCAD.CAD.Library.Analysis.Extraction;
using ELPROCAD.CAD.Library.CadEntity;
using ELPROCAD.DataAccess.Contracts.MDBX.Objects;

namespace ELPROCAD.CAD.Data.Analysis.Import
{
	/// <summary>
	/// Holds the extracted data and link state for one CAD symbol during a sheet import.
	/// </summary>
	internal sealed class ImportBlock
	{
		/// <summary>
		/// Aspect paths requested by the current extraction.
		/// </summary>
		internal IReadOnlyList<IExtractedAspect> Aspects { get; } = Array.Empty<IExtractedAspect>();

		/// <summary>
		/// Stored aspect paths captured before the import applies any changes.
		/// </summary>
		internal Dictionary<AspectKind, IReadOnlyList<string>> OriginalAspectPaths { get; } = new();

		/// <summary>
		/// Creates an import entry for a main symbol or a physical member.
		/// </summary>
		internal ImportBlock(CadBlock block, IReadOnlyList<IExtractedAspect> aspects, bool isPhysicalMember = false)
		{
			Block = block;
			Aspects = aspects;
			IsMember = isPhysicalMember;

			// Existing Location consumers use this view of the complete extraction result.
			RequestedLevels = aspects
				.SingleOrDefault(aspect => aspect.Kind == AspectKind.Location)
				?.Levels.ToArray() ?? Array.Empty<string>();
		}

		/// <summary>
		/// Creates an import entry for a contact reference linked to an engineering object.
		/// </summary>
		internal ImportBlock(CadBlock block, CadAttribute designationAttribute, IReadOnlyList<IExtractedAspect> aspects) : this(block, aspects)
		{
			Attribute = designationAttribute;
			IsReferenceContact = true;
			IsMember = true;
		}

		internal CadBlock Block { get; }

		/// <summary>
		/// The designation attribute supplied for a contact reference.
		/// </summary>
		internal CadAttribute? Attribute { get; }

		/// <summary>
		/// The requested Location path used by Location-specific import steps.
		/// </summary>
		internal bool IsReferenceContact { get; }
		
		internal string[] RequestedLevels { get; }

		/// <summary>
		/// Indicates that the symbol refers to an object defined by a main symbol.
		/// </summary>
		internal bool IsMember { get; }

		/// <summary>
		/// The existing engineering object ID selected during initial link resolution.
		/// </summary>
		internal Guid? LinkedObjectId { get; set; }

		/// <summary>
		/// The engineering object ID from XData retained for link reconciliation.
		/// </summary>
		internal Guid? OriginalXDataId { get; set; }

		/// <summary>
		/// The persisted MDBX link for this CAD symbol, when one exists.
		/// </summary>
		internal ICadSymbolLink? RegisteredLink { get; set; }

		/// <summary>
		/// The terminal tags and their designations as read from this symbol.
		/// </summary>
		internal IReadOnlyList<(string Tag, string Designation)> Terminals { get; set; }
			= Array.Empty<(string Tag, string Designation)>();

		/// <summary>
		/// Gets or sets the object identifier inherited by a copied main symbol.
		/// Null indicates that the block has not been classified as a copy.
		/// </summary>
		internal Guid? CopiedObjectId { get; set; }

		/// <summary>
		/// The source Location node used by Location-specific import steps.
		/// </summary>
		internal Guid? SourceLocationId { get; set; }

		/// <summary>
		/// The previously stored Location path used by Location-specific change checks.
		/// </summary>
		internal string[] OriginalLevels { get; set; } = Array.Empty<string>();

		/// <summary>
		/// Indicates that the member is a physical symbol with terminals of its own.
		/// </summary>
		internal bool IsPhysicalMember => IsMember && !IsReferenceContact;
	}
}
