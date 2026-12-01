using ELPROCAD.DataAccess.Contracts.PDSX.BlockGroups;
using ELPROCAD.DataAccess.Contracts.PDSX.BlockNames;
using ELPROCAD.DataAccess.Validation.PDSX.BlockNames;
using System.Data;

namespace ELPROCAD.DataAccess.Analysis.BlockNames
{
	/// <summary>
	/// An immutable snapshot created once per analysis. Matching never accesses a database.
	/// A null result means that the caller should use the group's configured behavior.
	/// </summary>
	internal sealed class BlockNameRuleSet
	{
		private readonly Rule[] _rules;

		internal BlockNameRuleSet(IEnumerable<IBlockNameRule> rules)
		{
			if (rules == null) 
				throw new ArgumentNullException(nameof(rules));
			var validator = new BlockNameRuleValidator();
			var snapshot = new List<Rule>();
			var ids = new HashSet<Guid>();

			foreach (var rule in rules)
			{
				if (rule == null)
					throw new ArgumentException("The rule collection contains a null entry.", nameof(rules));

				if (!ids.Add(rule.Id))
					throw new ArgumentException("The rule collection contains duplicate identifiers.", nameof(rules));

				if (!rule.IsEnabled) 
					continue;

				var validation = validator.Validate(rule);

				if (!validation.IsValid)
					throw new ArgumentException(string.Join("; ", validation.Errors.Select(x => x.ErrorMessage)), nameof(rules));

				snapshot.Add(new Rule(rule));
			}
			_rules = snapshot.OrderByDescending(x => x.Priority).ToArray();
		}

		internal AnalysisBehavior? Resolve(string blockName)
		{
			if (string.IsNullOrWhiteSpace(blockName))
				throw new ArgumentException("A block name is required.", nameof(blockName));

			var name = blockName.ToUpperInvariant();
			Rule? winner = null;

			foreach (var rule in _rules)
			{
				if (winner != null && rule.Priority < winner.Priority) break;
				if (!Matches(rule.Pattern, name)) continue;
				if (winner != null)
					throw new InvalidOperationException(
						$"Block '{blockName}' matches rules '{winner.Name}' ({winner.Id}) and " +
						$"'{rule.Name}' ({rule.Id}) at priority {rule.Priority}.");
				winner = rule;
			}
			return winner?.Behavior;
		}

		// Only '*' and '?' are special. All other characters are matched literally.
		private static bool Matches(string pattern, string name)
		{
			var p = 0;
			var n = 0;
			var star = -1;
			var retry = 0;

			while (n < name.Length)
			{
				if (p < pattern.Length && (pattern[p] == '?' || pattern[p] == name[n]))
				{
					p++; n++;
				}
				else if (p < pattern.Length && pattern[p] == '*')
				{
					star = p++;
					retry = n;
				}
				else if (star >= 0)
				{
					p = star + 1;
					n = ++retry;
				}
				else return false;
			}
			while (p < pattern.Length && pattern[p] == '*') p++;

			return p == pattern.Length;
		}

		private sealed class Rule
		{
			internal Guid Id { get; }
			internal string Name { get; }
			internal string Pattern { get; }
			internal int Priority { get; }
			internal AnalysisBehavior Behavior { get; }

			internal Rule(IBlockNameRule source)
			{
				Id = source.Id;
				Name = source.Name;
				Pattern = source.Pattern.ToUpperInvariant();
				Priority = source.Priority;
				Behavior = source.AnalysisBehavior;
			}
		}
	}
}
