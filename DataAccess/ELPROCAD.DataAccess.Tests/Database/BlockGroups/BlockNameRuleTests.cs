using DevExpress.Xpo;
using ELPROCAD.DataAccess.Analysis.BlockNames;
using ELPROCAD.DataAccess.Contracts.PDSX.BlockGroups;
using ELPROCAD.DataAccess.Contracts.PDSX.BlockNames;
using ELPROCAD.DataAccess.CRUD;
using ELPROCAD.DataAccess.Database;
using ELPROCAD.DataAccess.Models.PDSX.BlockNames;
using ELPROCAD.DataAccess.Validation.PDSX.BlockNames;
using Xunit;

namespace ELPROCAD.DataAccess.Tests.Database
{
	public sealed class BlockNameRuleTests : IDisposable
	{
		private readonly string _directory = Path.Combine(Path.GetTempPath(), "ELPROCAD.BlockNameRuleTests", Guid.NewGuid().ToString("N"));

		[Fact(DisplayName = "Block name rules survive PDSX reinitialization with their settings and version intact")]
		public void Reinitialize_PreservesRule()
		{
			var path = Path.Combine(_directory, "Project.pdsx");
			var initializer = new DataAccessInitializer();
			initializer.InitializePdsx(path);
			var database = new DatabaseAccess(DatabaseConnectionStrings.Create(path));
			var rule = Rule(" epcbi05c ", 120, AnalysisBehavior.ContactReference);
			rule.IsEnabled = false;
			database.Execute(uow => { uow.Save(rule); uow.CommitChanges(); });
			var reader = new Read(database);
			var before = reader.GetById<BlockNameRule>(rule.Id)!;
			initializer.InitializePdsx(path);
			var after = reader.GetById<BlockNameRule>(rule.Id)!;
			Assert.Equal(before.Id, after.Id);
			Assert.Equal("EPCBI05C", after.Pattern);
			Assert.Equal(rule.Name, after.Name);
			Assert.Equal(120, after.Priority);
			Assert.Equal(AnalysisBehavior.ContactReference, after.AnalysisBehavior);
			Assert.False(after.IsEnabled);
			Assert.NotNull(after.LoadedVersion);
			Assert.Equal(before.LoadedVersion, after.LoadedVersion);
		}

		[Fact(DisplayName = "Complete block names match case-insensitively without implicit prefix matching")]
		public void ExactName_IsAnchored()
		{
			var rules = new BlockNameRuleSet(new[] { Rule("EPCBI05C", 10) });
			Assert.Equal(AnalysisBehavior.ContactReference, rules.Resolve("epcbi05c"));
			Assert.Null(rules.Resolve("XEPCBI05C"));
			Assert.Null(rules.Resolve("EPCBI05CX"));
			Assert.Null(rules.Resolve("EPCBI05"));
		}

		[Fact(DisplayName = "Question marks match one character and stars match zero or more characters")]
		public void Wildcards_HaveExplicitSemantics()
		{
			var one = new BlockNameRuleSet(new[] { Rule("EPCB?3C?", 10, AnalysisBehavior.SignalReference) });
			Assert.Equal(AnalysisBehavior.SignalReference, one.Resolve("EPCBA3C0"));
			Assert.Null(one.Resolve("EPCB3C0"));
			Assert.Null(one.Resolve("EPCBA3C00"));
			var many = new BlockNameRuleSet(new[] { Rule("EPCB*3C*", 10) });
			Assert.NotNull(many.Resolve("EPCB3C"));
			Assert.NotNull(many.Resolve("EPCBA3CX3C0"));
			Assert.Null(many.Resolve("OTHER3C"));
			var literal = new BlockNameRuleSet(new[] { Rule("EPCB[1].A", 10) });
			Assert.NotNull(literal.Resolve("EPCB[1].A"));
			Assert.Null(literal.Resolve("EPCB1XA"));
		}

		[Fact(DisplayName = "Only explicit priority selects the winning variant rule")]
		public void HighestPriority_WinsRegardlessOfOrder()
		{
			var broad = Rule("EPCB*", 10, AnalysisBehavior.EngineeringObject);
			var specific = Rule("EPCBI05C", 20, AnalysisBehavior.ContactReference);
			foreach (var input in new[] { new[] { broad, specific }, new[] { specific, broad } })
			{
				var rules = new BlockNameRuleSet(input);
				Assert.Equal(AnalysisBehavior.ContactReference, rules.Resolve("EPCBI05C"));
				Assert.Equal(AnalysisBehavior.EngineeringObject, rules.Resolve("EPCBAOS0"));
			}
			broad.Priority = 30;
			Assert.Equal(AnalysisBehavior.EngineeringObject,
				new BlockNameRuleSet(new[] { specific, broad }).Resolve("EPCBI05C"));
		}

		[Fact(DisplayName = "Matching rules with equal winning priority report an ambiguity even for equal behaviors")]
		public void EqualWinningPriority_IsRejected()
		{
			var first = Rule("EPCB*", 10);
			var second = Rule("EPCBI05C", 10);
			var rules = new BlockNameRuleSet(new[] { first, second });
			var error = Assert.Throws<InvalidOperationException>(() => rules.Resolve("EPCBI05C"));
			Assert.Contains(first.Id.ToString(), error.Message);
			Assert.Contains(second.Id.ToString(), error.Message);
			Assert.Contains("EPCBI05C", error.Message);
			var winner = Rule("EPCBI05C", 20, AnalysisBehavior.Ignore);
			Assert.Equal(AnalysisBehavior.Ignore,
				new BlockNameRuleSet(new[] { first, second, winner }).Resolve("EPCBI05C"));
		}

		[Fact(DisplayName = "Disabled and nonmatching rules leave the group behavior to the caller")]
		public void NoMatch_ReturnsNoOverride()
		{
			var disabled = Rule("EPCB*", 100);
			disabled.IsEnabled = false;
			var rules = new BlockNameRuleSet(new[] { disabled, Rule("OTHER*", 10) });
			Assert.Null(rules.Resolve("EPCBI05C"));
			Assert.Null(new BlockNameRuleSet(Array.Empty<IBlockNameRule>()).Resolve("EPCBI05C"));
			var groupBehavior = AnalysisBehavior.SignalReference;
			Assert.Equal(groupBehavior, rules.Resolve("EPCBA3C0") ?? groupBehavior);
		}

		[Fact(DisplayName = "Changing source rules does not change an analysis already using their snapshot")]
		public void Snapshot_IsIndependentOfMutableInputs()
		{
			var source = Rule("EPCBI05C", 10);
			var inputs = new List<IBlockNameRule> { source };
			var snapshot = new BlockNameRuleSet(inputs);
			source.Pattern = "OTHER*";
			source.AnalysisBehavior = AnalysisBehavior.Ignore;
			source.Priority = 99;
			source.IsEnabled = false;
			inputs.Clear();
			Assert.Equal(AnalysisBehavior.ContactReference, snapshot.Resolve("EPCBI05C"));
			Assert.Null(snapshot.Resolve("OTHER"));
		}

		[Fact(DisplayName = "Invalid patterns, priorities and unspecified behaviors are rejected")]
		public void InvalidRules_AreRejected()
		{
			var validator = new BlockNameRuleValidator();
			var empty = Rule("", 0);
			Assert.False(validator.Validate(empty).IsValid);
			Assert.False(validator.Validate(Rule("A B", 0)).IsValid);
			Assert.False(validator.Validate(Rule(new string('A', 129), 0)).IsValid);
			Assert.False(validator.Validate(Rule("EPCB*", -1)).IsValid);
			Assert.False(validator.Validate(Rule("EPCB*", 0, AnalysisBehavior.Unspecified)).IsValid);
			Assert.False(validator.Validate(Rule("EPCB*", 0, (AnalysisBehavior)999)).IsValid);
			Assert.Throws<ArgumentException>(() => new BlockNameRuleSet(new[] { empty }));
			var duplicate = Rule("EPCB*", 0);
			Assert.Throws<ArgumentException>(() => new BlockNameRuleSet(new[] { duplicate, duplicate }));
		}

		[Fact(DisplayName = "Rules in separate PDSX databases remain independent")]
		public void ProjectRules_AreIsolated()
		{
			var firstPath = Path.Combine(_directory, "First.pdsx");
			var secondPath = Path.Combine(_directory, "Second.pdsx");
			var initializer = new DataAccessInitializer();
			// This test supplies its own rules instead of the bundled catalogue.
			initializer.Initialize(firstPath, typeof(BlockNameRule));
			initializer.Initialize(secondPath, typeof(BlockNameRule));

			initializer.InitializePdsx(firstPath);
			initializer.InitializePdsx(secondPath);
			var first = new DatabaseAccess(DatabaseConnectionStrings.Create(firstPath));
			var second = new DatabaseAccess(DatabaseConnectionStrings.Create(secondPath));
			first.Execute(uow => { uow.Save(Rule("EPCBI05C", 10)); uow.CommitChanges(); });
			Assert.Single(new Read(first).GetAll<BlockNameRule>());
			Assert.Empty(new Read(second).GetAll<BlockNameRule>());
		}

		private static BlockNameRule Rule(string pattern, int priority,
			AnalysisBehavior behavior = AnalysisBehavior.ContactReference) => new()
			{
				Name = "Test rule",
				Pattern = pattern,
				Priority = priority,
				AnalysisBehavior = behavior
			};

		public void Dispose()
		{
			if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
		}
	}
}
