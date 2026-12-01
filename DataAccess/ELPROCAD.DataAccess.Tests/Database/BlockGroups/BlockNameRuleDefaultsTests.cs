using System.Text;
using DevExpress.Xpo;
using ELPROCAD.DataAccess.Analysis.BlockNames;
using ELPROCAD.DataAccess.Contracts.PDSX.BlockGroups;
using ELPROCAD.DataAccess.Database;
using ELPROCAD.DataAccess.Models.PDSX.BlockNames;
using Xunit;

namespace ELPROCAD.DataAccess.Tests.Database
{
	public sealed class BlockNameRuleDefaultsTests : IDisposable
	{
		private readonly string _directory = Path.Combine(Path.GetTempPath(), "ELPROCAD.BlockNameRuleDefaultsTests", Guid.NewGuid().ToString("N"));

		[Fact(DisplayName = "A new PDSX receives the JSON rule catalogue with independent versioned records")]
		public void NewDatabase_CopiesRules()
		{
			var initializer = new DataAccessInitializer();
			var first = initializer.InitializePdsx(Path.Combine(_directory, "First.pdsx"));
			var second = initializer.InitializePdsx(Path.Combine(_directory, "Second.pdsx"));
			var rules = first.BlockNameRule.GetAll();
			Assert.Equal(4, rules.Count);
			Assert.Equal(new[] { "EPCBI*", "EPCB?3C*", "EPCB_GRID_X", "EPCB_GRID_Y" }.OrderBy(x => x),
				rules.Select(x => x.Pattern).OrderBy(x => x));
			var other = second.BlockNameRule.GetAll().ToDictionary(x => x.Pattern);
			Assert.All(rules, rule =>
			{
				Assert.True(rule.IsEnabled);
				Assert.NotNull(rule.LoadedVersion);
				Assert.NotEqual(rule.Id, other[rule.Pattern].Id);
				Assert.Equal(rule.Name, other[rule.Pattern].Name);
				Assert.Equal(rule.Priority, other[rule.Pattern].Priority);
				Assert.Equal(rule.AnalysisBehavior, other[rule.Pattern].AnalysisBehavior);
			});
			Assert.Equal(225, first.BlockGroup.GetAll().Count);
		}

		[Fact(DisplayName = "Default rules match configurable name families without enumerating contact variants")]
		public void DefaultPatterns_AreNotLimitedToLegacyVariants()
		{
			var repository = new DataAccessInitializer().InitializePdsx(Path.Combine(_directory, "Project.pdsx"));
			var rules = new BlockNameRuleSet(repository.BlockNameRule.GetAll());
			Assert.Equal(AnalysisBehavior.ContactReference, rules.Resolve("epcbi05c"));
			Assert.Equal(AnalysisBehavior.ContactReference, rules.Resolve("EPCBI_NEW_VARIANT"));
			Assert.Equal(AnalysisBehavior.SignalReference, rules.Resolve("EPCBA3C0"));
			// The signal group takes precedence even when both patterns match.
			Assert.Equal(AnalysisBehavior.SignalReference, rules.Resolve("EPCBI3C_NEW"));
			Assert.Equal(AnalysisBehavior.GridDefinition, rules.Resolve("EPCB_GRID_X"));
			Assert.Equal(AnalysisBehavior.GridDefinition, rules.Resolve("epcb_grid_y"));
			Assert.Null(rules.Resolve("EPCBAOS0"));
			Assert.Null(rules.Resolve("CUSTOM_BLOCK"));
		}

		[Fact(DisplayName = "Reinitialization preserves modified, disabled, deleted and project-created rules")]
		public void Reinitialize_DoesNotMergeOrOverwriteDefaults()
		{
			var path = Path.Combine(_directory, "Project.pdsx");
			var initializer = new DataAccessInitializer();
			var repository = initializer.InitializePdsx(path);
			var rule = repository.BlockNameRule.GetAll().Single(x => x.Pattern == "EPCBI*");
			rule.Name = "Company reference symbols";
			rule.Pattern = "COMPANY_REF_*";
			rule.Priority = 500;
			rule.AnalysisBehavior = AnalysisBehavior.Ignore;
			rule.IsEnabled = false;
			Assert.True(repository.BlockNameRule.Update(rule).Validation.IsValid);
			var custom = repository.BlockNameRule.Create("Custom reference", "CUSTOM_*", 600,
				AnalysisBehavior.ContactReference);
			Assert.True(custom.Validation.IsValid);
			new DatabaseAccess(DatabaseConnectionStrings.Create(path)).Execute(uow =>
			{
				// Simulate a deliberate removal; the public API currently supports disabling.
				uow.Delete(new XPQuery<BlockNameRule>(uow).Single(x => x.Pattern == "EPCB_GRID_X"));
				uow.CommitChanges();
			});
			var before = repository.BlockNameRule.GetAll().ToDictionary(x => x.Id);
			initializer.InitializePdsx(path);
			var after = initializer.InitializePdsx(path).BlockNameRule.GetAll();
			Assert.Equal(before.Count, after.Count);
			foreach (var stored in after)
			{
				var expected = before[stored.Id];
				Assert.Equal(expected.Name, stored.Name);
				Assert.Equal(expected.Pattern, stored.Pattern);
				Assert.Equal(expected.Priority, stored.Priority);
				Assert.Equal(expected.AnalysisBehavior, stored.AnalysisBehavior);
				Assert.Equal(expected.IsEnabled, stored.IsEnabled);
				Assert.Equal(expected.LoadedVersion, stored.LoadedVersion);
			}
			Assert.DoesNotContain(after, x => x.Pattern == "EPCBI*" || x.Pattern == "EPCB_GRID_X");
			Assert.Contains(after, x => x.Id == custom.Value!.Id);
		}

		[Fact(DisplayName = "An existing empty rule table is not repopulated during initialization")]
		public void ExistingDatabase_DoesNotReceiveRules()
		{
			var path = Path.Combine(_directory, "Existing.pdsx");
			var initializer = new DataAccessInitializer();
			initializer.Initialize(path, typeof(BlockNameRule));
			Assert.Empty(initializer.InitializePdsx(path).BlockNameRule.GetAll());
		}

		[Fact(DisplayName = "Invalid or duplicate default rules are rejected before persistence")]
		public void InvalidCatalogues_AreRejected()
		{
			const string valid = "{\"Name\":\"Rule\",\"Pattern\":\"EPCB*\",\"Priority\":10,\"AnalysisBehavior\":\"Ignore\",\"IsEnabled\":true}";
			foreach (var json in new[]
			{
				"[]", "[null]", "[" + valid + "," + valid + "]",
				"[" + valid.Replace("Ignore", "Unspecified") + "]",
				"[" + valid.Replace("Ignore", "UnknownBehavior") + "]",
				"[" + valid.Replace(":10", ":-1") + "]"
			})
			{
				using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
				Assert.Throws<InvalidOperationException>(() => BlockNameRuleDefaults.ReadCatalogue(stream));
			}
		}

		public void Dispose()
		{
			if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
		}
	}
}
