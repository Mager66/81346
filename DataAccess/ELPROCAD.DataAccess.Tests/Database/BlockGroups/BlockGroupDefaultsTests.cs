using DevExpress.Xpo;
using ELPROCAD.DataAccess.Contracts.PDSX.BlockGroups;
using ELPROCAD.DataAccess.Database;
using ELPROCAD.DataAccess.Models.PDSX.BlockGroups;
using Xunit;

namespace ELPROCAD.DataAccess.Tests.Database
{
	public sealed class BlockGroupDefaultsTests : IDisposable
	{
		private readonly string _directory = Path.Combine(Path.GetTempPath(), "ELPROCAD.BlockGroupDefaultsTests", Guid.NewGuid().ToString("N"));

		[Fact(DisplayName = "New PDSX databases contain the complete group catalogue without block name rules")]
		public void NewDatabase_CopiesCatalogue()
		{
			var repository = new DataAccessInitializer().InitializePdsx(Path.Combine(_directory, "Project.pdsx"));
			var groups = repository.BlockGroup.GetAll();

			Assert.Equal(225, groups.Count);
			Assert.Equal(225, groups.Select(x => x.Code).Distinct().Count());
			Assert.Equal(225, groups.Select(x => x.EpcGroupId).Distinct().Count());
			Assert.Equal("Miscellaneous I-blocks", repository.BlockGroup.GetByCode("00")!.Name);
			Assert.Equal("PLC terminal definition", repository.BlockGroup.GetByCode("9G")!.Name);
			Assert.Equal("User-defined", repository.BlockGroup.GetByCode("FZ")!.Name);
			Assert.Equal("Reserved", repository.BlockGroup.GetByCode("25")!.Name);
			Assert.Null(repository.BlockGroup.GetByCode("EPCB009"));
			Assert.All(groups, group =>
			{
				Assert.True(group.EpcGroupId.HasValue);
				Assert.NotEqual(Guid.Empty, group.EpcGroupId!.Value);
				Assert.NotEqual(group.Id, group.EpcGroupId.Value);
				Assert.True(group.IsEnabled);
				Assert.NotNull(group.LoadedVersion);
				Assert.Equal(group.Code == "3C" ? AnalysisBehavior.SignalReference : AnalysisBehavior.Unspecified,
					group.AnalysisBehavior);
			});
		}

		[Fact(DisplayName = "Projects share catalogue source identities but own separate group records")]
		public void TwoProjects_HaveStableSourceIdsAndDistinctProjectIds()
		{
			var initializer = new DataAccessInitializer();
			var first = initializer.InitializePdsx(Path.Combine(_directory, "First.pdsx")).BlockGroup.GetAll();
			var second = initializer.InitializePdsx(Path.Combine(_directory, "Second.pdsx")).BlockGroup.GetAll()
				.ToDictionary(x => x.Code);

			foreach (var group in first)
			{
				Assert.Equal(group.EpcGroupId, second[group.Code].EpcGroupId);
				Assert.NotEqual(group.Id, second[group.Code].Id);
			}
		}

		[Fact(DisplayName = "Reinitialization preserves customization, disabled groups, deletions and local groups")]
		public void Reinitialize_PreservesProjectChanges()
		{
			var path = Path.Combine(_directory, "Project.pdsx");
			var initializer = new DataAccessInitializer();
			var repository = initializer.InitializePdsx(path);
			var group = repository.BlockGroup.GetByCode("EA")!;
			var sourceId = group.EpcGroupId;
			group.Code = "CUSTOM-EA";
			group.Name = "Customized group";
			group.Description = "Project description";
			group.AnalysisBehavior = AnalysisBehavior.EngineeringObject;
			group.IsEnabled = false;
			var updated = repository.BlockGroup.Update(group);
			Assert.True(updated.Validation.IsValid);
			var local = repository.BlockGroup.Create("LOCAL", "Local group");
			Assert.True(local.Validation.IsValid);

			// Simulate a deliberate removal directly; there is no public group delete API yet.
			var database = new DatabaseAccess(DatabaseConnectionStrings.Create(path));
			database.Execute(uow =>
			{
				uow.Delete(new XPQuery<BlockGroup>(uow).Single(x => x.Code == "EB"));
				uow.CommitChanges();
			});
			var before = repository.BlockGroup.GetAll().ToDictionary(x => x.Id, x => x.LoadedVersion);

			initializer.InitializePdsx(path);
			var reopened = initializer.InitializePdsx(path);
			var stored = reopened.BlockGroup.GetById(group.Id)!;
			Assert.Equal(sourceId, stored.EpcGroupId);
			Assert.Equal("CUSTOM-EA", stored.Code);
			Assert.Equal("Customized group", stored.Name);
			Assert.Equal("Project description", stored.Description);
			Assert.Equal(AnalysisBehavior.EngineeringObject, stored.AnalysisBehavior);
			Assert.False(stored.IsEnabled);
			Assert.Null(reopened.BlockGroup.GetByCode("EA"));
			Assert.Null(reopened.BlockGroup.GetByCode("EB"));
			Assert.Equal(local.Value!.Id, reopened.BlockGroup.GetByCode("LOCAL")!.Id);
			Assert.Null(reopened.BlockGroup.GetByCode("LOCAL")!.EpcGroupId);
			var after = reopened.BlockGroup.GetAll();
			Assert.Equal(before.Count, after.Count);
			Assert.All(after, x => Assert.Equal(before[x.Id], x.LoadedVersion));
		}

		[Fact(DisplayName = "An existing empty group table is not populated during PDSX reinitialization")]
		public void ExistingDatabase_DoesNotReceiveDefaults()
		{
			var path = Path.Combine(_directory, "Existing.pdsx");
			var initializer = new DataAccessInitializer();
			initializer.Initialize(path, typeof(BlockGroup));

			var repository = initializer.InitializePdsx(path);
			Assert.Empty(repository.BlockGroup.GetAll());
		}

		public void Dispose()
		{
			if (Directory.Exists(_directory))
				Directory.Delete(_directory, recursive: true);
		}
	}
}
