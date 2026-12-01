using DevExpress.Xpo;
using ELPROCAD.DataAccess.Contracts.PDSX.BlockGroups;
using ELPROCAD.DataAccess.Models.PDSX.BlockGroups;
using ELPROCAD.DataAccess.Validation.PDSX.BlockGroups;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ELPROCAD.DataAccess.Serialization;

namespace ELPROCAD.DataAccess.Database
{
	/// <summary>
	/// Copies the bundled source catalogue into a newly created project database.
	/// The caller owns the transaction and must not invoke this during reinitialization.
	/// </summary>
	internal static class BlockGroupDefaults
	{
		private const string ResourceName = "ELPROCAD.DataAccess.Defaults.BlockGroups.json";

		internal static void Initialize(UnitOfWork unitOfWork)
		{
			if (unitOfWork == null)
				throw new ArgumentNullException(nameof(unitOfWork));

			using var stream = typeof(BlockGroupDefaults).Assembly.GetManifestResourceStream(ResourceName)
				?? throw new InvalidOperationException("The default block group catalogue was not found.");

			var entries = BlockGroupJson.Read<List<BlockGroupCatalogEntry>>(stream);

			var groups = new List<BlockGroup>();
			var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			var sourceIds = new HashSet<Guid>();
			var validator = new BlockGroupValidator();


			foreach (var entry in entries)
			{
				if (entry == null)
					throw new InvalidOperationException(
						"The catalogue contains a null group.");

				var sourceId = entry.EpcGroupId;

				if (sourceId == Guid.Empty || !sourceIds.Add(sourceId))
					throw new InvalidOperationException(
						"The catalogue contains an invalid or duplicate source identifier.");

				if (!Enum.TryParse(entry.AnalysisBehavior, out AnalysisBehavior behavior) ||
					!Enum.IsDefined(typeof(AnalysisBehavior), behavior))
					throw new InvalidOperationException(
						"The catalogue contains an invalid analysis behavior.");

				if (entry.NativeNames == null || entry.NativeNames.Any(x =>
					string.IsNullOrWhiteSpace(x.Key) ||
					string.IsNullOrWhiteSpace(x.Value)))
					throw new InvalidOperationException(
						"The catalogue contains invalid localized names.");

				var group = new BlockGroup
				{
					// Project identities differ; source identities remain shared across projects.
					Id = Guid.NewGuid(),
					EpcGroupId = sourceId,
					Code = entry.Code,
					Name = entry.Name,
					Fixed = entry.Fixed,
					NativeNamesJson = BlockGroupJson.Write(entry.NativeNames),
					AnalysisBehavior = behavior,
					IsEnabled = true
				};

				if (!validator.Validate(group).IsValid || !codes.Add(group.Code))
					throw new InvalidOperationException($"The catalogue contains an invalid or duplicate group '{group.Code}'.");

				groups.Add(group);
			}

			if (groups.Count == 0)
				throw new InvalidOperationException("The default block group catalogue is empty.");

			foreach (var group in groups)
				unitOfWork.Save(group);
		}
	}
}
