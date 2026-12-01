using ELPROCAD.DataAccess.Contracts.PDSX.BlockGroups;
using ELPROCAD.DataAccess.Contracts.PDSX.BlockNames;

namespace ELPROCAD.DataAccess.Analysis.BlockNames
{
	/// <summary>Creates a detached classification snapshot for one analysis operation.</summary>
	public static class BlockNameClassification
	{
		public static IBlockNameClassifier Create(
		  IEnumerable<IBlockGroup> groups, IEnumerable<IBlockNameRule> rules) =>
		  new Classifier(groups, rules);

		private sealed class Classifier : IBlockNameClassifier
		{
			private readonly BlockNameRuleSet _rules;
			private readonly Dictionary<string, AnalysisBehavior> _groups =
				new(StringComparer.OrdinalIgnoreCase);

			internal Classifier(IEnumerable<IBlockGroup> groups, IEnumerable<IBlockNameRule> rules)
			{
				if (groups == null) throw new ArgumentNullException(nameof(groups));
				_rules = new BlockNameRuleSet(rules);
				foreach (var group in groups)
				{
					if (group == null || string.IsNullOrWhiteSpace(group.Code))
						throw new ArgumentException("The group catalogue contains an invalid entry.", nameof(groups));
					if (!Enum.IsDefined(typeof(AnalysisBehavior), group.AnalysisBehavior))
						throw new ArgumentException($"Group '{group.Code}' has an invalid analysis behavior.", nameof(groups));
					var code = group.Code.Trim();
					if (_groups.ContainsKey(code))
						throw new ArgumentException($"Duplicate group code '{code}'.", nameof(groups));
					_groups.Add(code, group.IsEnabled ? group.AnalysisBehavior : AnalysisBehavior.Ignore);
				}
			}

			public AnalysisBehavior Resolve(string blockName)
			{
				// Explicit name rules support other naming conventions as well as EPCB variants.
				var variant = _rules.Resolve(blockName);
				if (variant.HasValue) return variant.Value;

				// The EPCB fallback layout is centralized here, never in CAD import consumers.
				if (blockName.Length < 7 || !blockName.StartsWith("EPCB", StringComparison.OrdinalIgnoreCase))
					return AnalysisBehavior.Unspecified;

				var code = blockName.Substring(5, 2);
				return _groups.TryGetValue(code, out var behavior)
					? behavior : AnalysisBehavior.Unspecified;
			}
		}
	}
}
