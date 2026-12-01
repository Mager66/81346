using DevExpress.Xpo;
using ELPROCAD.DataAccess.Contracts.PDSX.BlockGroups;
using ELPROCAD.DataAccess.Models.PDSX.BlockNames;
using ELPROCAD.DataAccess.Serialization;
using ELPROCAD.DataAccess.Validation.PDSX.BlockNames;

namespace ELPROCAD.DataAccess.Database
{
	/// <summary>Seeds new databases only. The initializer owns the transaction and commit.</summary>
	internal static class BlockNameRuleDefaults
	{
		private const string ResourceName = "ELPROCAD.DataAccess.Defaults.BlockNameRules.json";

		internal static void Initialize(UnitOfWork unitOfWork)
		{
			if (unitOfWork == null) throw new ArgumentNullException(nameof(unitOfWork));
			using var stream = typeof(BlockNameRuleDefaults).Assembly.GetManifestResourceStream(ResourceName)
				?? throw new InvalidOperationException($"Embedded resource '{ResourceName}' was not found.");

			// Parse and validate every entry before adding any records to the unit of work.
			var rules = ReadCatalogue(stream);
			foreach (var rule in rules)
				unitOfWork.Save(rule);
		}

		internal static IReadOnlyList<BlockNameRule> ReadCatalogue(Stream stream)
		{

			if (stream == null) 
				throw new ArgumentNullException(nameof(stream));

			var entries = BlockGroupJson.Read<List<BlockNameRuleCatalogEntry>>(stream);
			var rules = new List<BlockNameRule>();
			var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			var patternsByPriority = new HashSet<(string Pattern, int Priority)>();
			var validator = new BlockNameRuleValidator();

			foreach (var entry in entries)
			{
				if (entry == null)
					throw new InvalidOperationException("The default rule catalogue contains a null entry.");
				if (!Enum.TryParse(entry.AnalysisBehavior, out AnalysisBehavior behavior) ||
					!Enum.IsDefined(typeof(AnalysisBehavior), behavior))
					throw new InvalidOperationException($"Rule '{entry.Name}' has an invalid analysis behavior.");

				var rule = new BlockNameRule
				{
					// Each project owns independent rule records and may customize every setting.
					Id = Guid.NewGuid(),
					Name = entry.Name,
					Pattern = entry.Pattern,
					Priority = entry.Priority,
					AnalysisBehavior = behavior,
					IsEnabled = entry.IsEnabled
				};
				var validation = validator.Validate(rule);
				if (!validation.IsValid)
					throw new InvalidOperationException($"Invalid default rule '{entry.Name}': " +
						string.Join("; ", validation.Errors.Select(x => x.ErrorMessage)));
				if (!names.Add(rule.Name) || !patternsByPriority.Add((rule.Pattern, rule.Priority)))
					throw new InvalidOperationException($"Duplicate default rule '{entry.Name}'.");
				rules.Add(rule);
			}

			if (rules.Count == 0)
				throw new InvalidOperationException("The default block name rule catalogue is empty.");
			return rules.AsReadOnly();
		}
	}
}
