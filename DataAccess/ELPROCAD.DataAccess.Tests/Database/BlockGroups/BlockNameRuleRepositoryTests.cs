using ELPROCAD.DataAccess.Analysis.BlockNames;
using ELPROCAD.DataAccess.Contracts.PDSX.BlockGroups;
using ELPROCAD.DataAccess.Contracts.PDSX.BlockNames;
using ELPROCAD.DataAccess.Models.PDSX.BlockNames;
using ELPROCAD.DataAccess.Repositories.PDSX;
using Xunit;

namespace ELPROCAD.DataAccess.Tests.Database
{
	public sealed class BlockNameRuleRepositoryTests : IDisposable
	{
		private readonly string _directory = Path.Combine(Path.GetTempPath(), "ELPROCAD.BlockNameRuleRepositoryTests", Guid.NewGuid().ToString("N"));
		private readonly string _path;
		private readonly IPdsxRepository _repository;

		public BlockNameRuleRepositoryTests()
		{
			_path = Path.Combine(_directory, "Project.pdsx");
			// CRUD tests provide their own rules; defaults have separate integration tests.
			new DataAccessInitializer().Initialize(_path, typeof(BlockNameRule));
			_repository = new DataAccessInitializer().InitializePdsx(_path);
		}

		[Fact(DisplayName = "The PDSX facade creates and reads normalized versioned variant rules")]
		public void Create_RoundTrips()
		{
			var result = _repository.BlockNameRule.Create("Contact picture", " epcbi05c ", 100,
				AnalysisBehavior.ContactReference, false);
			Assert.True(result.Validation.IsValid);
			Assert.NotNull(result.Value);
			var stored = _repository.BlockNameRule.GetById(result.Value!.Id)!;
			Assert.Equal("Contact picture", stored.Name);
			Assert.Equal("EPCBI05C", stored.Pattern);
			Assert.Equal(100, stored.Priority);
			Assert.Equal(AnalysisBehavior.ContactReference, stored.AnalysisBehavior);
			Assert.False(stored.IsEnabled);
			Assert.NotNull(stored.LoadedVersion);
			Assert.Equal(result.Value.LoadedVersion, stored.LoadedVersion);
			Assert.Null(_repository.BlockNameRule.GetById(Guid.NewGuid()));
		}

		[Fact(DisplayName = "Reading rules includes disabled entries and orders by priority then name")]
		public void GetAll_IsOrderedAndMaterialized()
		{
			Add("Lower", "EPCB*", 10);
			var disabled = Add("Zulu", "OTHER*", 20);
			disabled.IsEnabled = false;
			Assert.True(_repository.BlockNameRule.Update(disabled).Validation.IsValid);
			Add("alpha", "EPCBI05C", 20);
			var rows = _repository.BlockNameRule.GetAll();
			Assert.Equal(new[] { "alpha", "Zulu", "Lower" }, rows.Select(x => x.Name));
			Assert.False(rows[1].IsEnabled);
			Assert.All(rows, x => Assert.NotNull(x.LoadedVersion));
			Add("Later", "NEW*", 30);
			Assert.Equal(3, rows.Count);
		}

		[Fact(DisplayName = "Invalid rule creation returns validation and inserts no rows")]
		public void Create_Invalid_IsRejected()
		{
			foreach (var result in new[]
			{
				_repository.BlockNameRule.Create("", "EPCB*", 0, AnalysisBehavior.Ignore),
				_repository.BlockNameRule.Create("Rule", "", 0, AnalysisBehavior.Ignore),
				_repository.BlockNameRule.Create("Rule", "A B", 0, AnalysisBehavior.Ignore),
				_repository.BlockNameRule.Create("Rule", "EPCB*", -1, AnalysisBehavior.Ignore),
				_repository.BlockNameRule.Create("Rule", "EPCB*", 0, AnalysisBehavior.Unspecified),
				_repository.BlockNameRule.Create("Rule", "EPCB*", 0, (AnalysisBehavior)999)
			})
			{
				Assert.False(result.Validation.IsValid);
				Assert.Null(result.Value);
			}
			Assert.Empty(_repository.BlockNameRule.GetAll());
		}

		[Fact(DisplayName = "Updating a rule persists all settings while preserving its identity")]
		public void Update_ChangesSettings()
		{
			var rule = Add("Original", "EPCB*", 10);
			var version = rule.LoadedVersion;
			rule.Name = "Changed";
			rule.Pattern = " epcb?3c? ";
			rule.Priority = 200;
			rule.AnalysisBehavior = AnalysisBehavior.SignalReference;
			rule.IsEnabled = false;
			var result = _repository.BlockNameRule.Update(rule);
			Assert.True(result.Validation.IsValid);
			Assert.Equal(rule.Id, result.Value!.Id);
			var stored = _repository.BlockNameRule.GetById(rule.Id)!;
			Assert.Equal("Changed", stored.Name);
			Assert.Equal("EPCB?3C?", stored.Pattern);
			Assert.Equal(200, stored.Priority);
			Assert.Equal(AnalysisBehavior.SignalReference, stored.AnalysisBehavior);
			Assert.False(stored.IsEnabled);
			Assert.NotEqual(version, stored.LoadedVersion);
		}

		[Fact(DisplayName = "A stale rule update cannot overwrite the first committed change")]
		public void Update_Stale_IsRejected()
		{
			var original = Add("Original", "EPCB*", 10);
			var first = _repository.BlockNameRule.GetById(original.Id)!;
			var stale = _repository.BlockNameRule.GetById(original.Id)!;
			first.Name = "Committed";
			var saved = _repository.BlockNameRule.Update(first);
			Assert.True(saved.Validation.IsValid);
			stale.Name = "Stale";
			var result = _repository.BlockNameRule.Update(stale);
			Assert.False(result.Validation.IsValid);
			Assert.Null(result.Value);
			var stored = _repository.BlockNameRule.GetById(original.Id)!;
			Assert.Equal("Committed", stored.Name);
			Assert.Equal(saved.Value!.LoadedVersion, stored.LoadedVersion);
		}

		[Fact(DisplayName = "Invalid rule updates preserve stored values and versions")]
		public void Update_Invalid_IsRejected()
		{
			var rule = Add("Original", "EPCB*", 10);
			var version = rule.LoadedVersion;
			rule.Pattern = "";
			rule.Priority = -1;
			var result = _repository.BlockNameRule.Update(rule);
			Assert.False(result.Validation.IsValid);
			Assert.Null(result.Value);
			var stored = _repository.BlockNameRule.GetById(rule.Id)!;
			Assert.Equal("EPCB*", stored.Pattern);
			Assert.Equal(10, stored.Priority);
			Assert.Equal(version, stored.LoadedVersion);
		}

		[Fact(DisplayName = "Rule updates require an existing record and its original version")]
		public void Update_MissingVersionOrRecord_IsRejected()
		{
			var rule = Add("Original", "EPCB*", 10);
			var input = new BlockNameRule
			{
				Id = rule.Id,
				Name = "Changed",
				Pattern = "OTHER*",
				Priority = 5,
				AnalysisBehavior = AnalysisBehavior.Ignore
			};
			Assert.False(_repository.BlockNameRule.Update(input).Validation.IsValid);
			input.LoadedVersion = rule.LoadedVersion;
			input.Id = Guid.NewGuid();
			Assert.False(_repository.BlockNameRule.Update(input).Validation.IsValid);
			Assert.Null(_repository.BlockNameRule.GetById(input.Id));
			Assert.Equal("Original", _repository.BlockNameRule.GetById(rule.Id)!.Name);
		}

		[Fact(DisplayName = "Persisted overlapping rules retain the central priority and ambiguity semantics")]
		public void StoredRules_UseCentralMatching()
		{
			Add("Broad", "EPCB*", 10);
			var specific = Add("Specific", "EPCBI05C", 20, AnalysisBehavior.ContactReference);
			Assert.Equal(AnalysisBehavior.ContactReference,
				new BlockNameRuleSet(_repository.BlockNameRule.GetAll()).Resolve("EPCBI05C"));
			Add("Conflicting", "EPCBI*", 20, AnalysisBehavior.Ignore);
			Assert.Throws<InvalidOperationException>(() =>
				new BlockNameRuleSet(_repository.BlockNameRule.GetAll()).Resolve("EPCBI05C"));
			specific.IsEnabled = false;
			Assert.True(_repository.BlockNameRule.Update(specific).Validation.IsValid);
			Assert.Equal(AnalysisBehavior.Ignore,
				new BlockNameRuleSet(_repository.BlockNameRule.GetAll()).Resolve("EPCBI05C"));
		}

		[Fact(DisplayName = "Rule repositories remain project-scoped and preserve updates during reinitialization")]
		public void ProjectsAndReinitialization_PreserveRules()
		{
			var rule = Add("Project one", "EPCB*", 10);
			rule.IsEnabled = false;
			var updated = _repository.BlockNameRule.Update(rule);
			Assert.True(updated.Validation.IsValid);
			var initializer = new DataAccessInitializer();
			
			var otherPath = Path.Combine(_directory, "Other.pdsx");
			initializer.Initialize(otherPath, typeof(BlockNameRule));
			var other = initializer.InitializePdsx(otherPath);

			Assert.Empty(other.BlockNameRule.GetAll());
			var second = other.BlockNameRule.Create("Project two", "EPCB*", 10, AnalysisBehavior.Ignore);
			Assert.True(second.Validation.IsValid);
			Assert.NotEqual(rule.Id, second.Value!.Id);
			Assert.Null(other.BlockNameRule.GetById(rule.Id));
			Assert.Null(_repository.BlockNameRule.GetById(second.Value.Id));
			var reopened = initializer.InitializePdsx(_path);
			var stored = Assert.Single(reopened.BlockNameRule.GetAll());
			Assert.Equal(rule.Id, stored.Id);
			Assert.Equal("Project one", stored.Name);
			Assert.False(stored.IsEnabled);
			Assert.Equal(updated.Value!.LoadedVersion, stored.LoadedVersion);
		}

		private IBlockNameRule Add(string name, string pattern, int priority,
			AnalysisBehavior behavior = AnalysisBehavior.EngineeringObject)
		{
			var result = _repository.BlockNameRule.Create(name, pattern, priority, behavior);
			Assert.True(result.Validation.IsValid, string.Join("; ", result.Validation.Errors.Select(x => x.ErrorMessage)));
			return result.Value!;
		}

		public void Dispose()
		{
			if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
		}
	}
}
