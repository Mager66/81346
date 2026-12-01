using ELPROCAD.DataAccess.Contracts.PDSX.BlockGroups;
using ELPROCAD.DataAccess.CRUD;
using ELPROCAD.DataAccess.Database;
using ELPROCAD.DataAccess.Models.PDSX.BlockGroups;
using ELPROCAD.DataAccess.Repositories.PDSX;
using ELPROCAD.DataAccess.Repositories.PDSX.BlockGroups;
using Xunit;

namespace ELPROCAD.DataAccess.Tests.Database.BlockGroups
{
	public sealed class BlockGroupRepositoryTests : IDisposable
	{
		private readonly string _directory = Path.Combine(Path.GetTempPath(), "ELPROCAD.BlockGroupRepositoryTests", Guid.NewGuid().ToString("N"));
		private readonly string _path;
		private readonly IPdsxRepository _pdsx;

		public BlockGroupRepositoryTests()
		{
			_path = Path.Combine(_directory, "Project.pdsx");
			// Create an empty schema; catalogue seeding is tested separately.
			new DataAccessInitializer().Initialize(_path, typeof(BlockGroup));
			_pdsx = new DataAccessInitializer().InitializePdsx(_path);
		}

		[Fact(DisplayName = "The PDSX facade creates and reads a versioned group using its normalized code")]
		public void Create_Read_RoundTrips()
		{
			var sourceId = Guid.NewGuid();
			var result = _pdsx.BlockGroup.Create(" 3c ", "Signal designation", AnalysisBehavior.SignalReference,
				"Project description", false, sourceId);
			Assert.True(result.Validation.IsValid);
			var group = result.Value!;
			Assert.NotNull(group.LoadedVersion);
			Assert.Equal("3C", group.Code);
			Assert.Equal(sourceId, group.EpcGroupId);
			Assert.Equal(group.Id, _pdsx.BlockGroup.GetByCode(" 3c ")!.Id);
			var loaded = _pdsx.BlockGroup.GetById(group.Id)!;
			Assert.Equal(AnalysisBehavior.SignalReference, loaded.AnalysisBehavior);
			Assert.Equal("Project description", loaded.Description);
			Assert.False(loaded.IsEnabled);
			Assert.NotNull(loaded.LoadedVersion);
		}

		[Fact(DisplayName = "Reading groups returns ordered versioned results and includes disabled entries")]
		public void GetAll_IncludesDisabledAndOrdersByCode()
		{
			Add("EB"); Add("3C");
			var disabled = Add("EA"); disabled.IsEnabled = false;
			Assert.True(_pdsx.BlockGroup.Update(disabled).Validation.IsValid);
			var groups = _pdsx.BlockGroup.GetAll();
			Assert.Equal(new[] { "3C", "EA", "EB" }, groups.Select(x => x.Code));
			Assert.All(groups, x => Assert.NotNull(x.LoadedVersion));
			Assert.False(groups[1].IsEnabled);
			Assert.Null(_pdsx.BlockGroup.GetById(Guid.NewGuid()));
			Assert.Null(_pdsx.BlockGroup.GetByCode("Missing"));
			Assert.Null(_pdsx.BlockGroup.GetByCode(" "));
		}

		[Fact(DisplayName = "Invalid groups and normalized duplicate codes return validation without inserting rows")]
		public void Create_InvalidAndDuplicate_AreRejected()
		{
			Assert.False(_pdsx.BlockGroup.Create("", "Name").Validation.IsValid);
			Assert.False(_pdsx.BlockGroup.Create("EA", "").Validation.IsValid);
			Assert.False(_pdsx.BlockGroup.Create("EA", "Name", (AnalysisBehavior)999).Validation.IsValid);
			Assert.False(_pdsx.BlockGroup.Create("EA", "Name", epcGroupId: Guid.Empty).Validation.IsValid);
			Assert.Empty(_pdsx.BlockGroup.GetAll());
			Add("EA");
			var duplicate = _pdsx.BlockGroup.Create(" ea ", "Other name");
			Assert.Null(duplicate.Value);
			Assert.Equal(nameof(IBlockGroup.Code), Assert.Single(duplicate.Validation.Errors).PropertyName);
			Assert.Single(_pdsx.BlockGroup.GetAll());
		}

		[Fact(DisplayName = "Updating a group preserves identity and source while saving project settings")]
		public void Update_PreservesIdentityAndSource()
		{
			var group = _pdsx.BlockGroup.Create("EA", "Original", epcGroupId: Guid.NewGuid()).Value!;
			var sourceId = group.EpcGroupId;
			var version = group.LoadedVersion;
			group.Code = " eb "; group.Name = "Customized"; group.Description = "New description";
			group.AnalysisBehavior = AnalysisBehavior.Ignore; group.IsEnabled = false;
			var result = _pdsx.BlockGroup.Update(group);
			Assert.True(result.Validation.IsValid);
			Assert.Equal(group.Id, result.Value!.Id);
			Assert.Equal(sourceId, result.Value.EpcGroupId);
			Assert.NotEqual(version, result.Value.LoadedVersion);
			Assert.Null(_pdsx.BlockGroup.GetByCode("EA"));
			var stored = _pdsx.BlockGroup.GetByCode("EB")!;
			Assert.Equal("Customized", stored.Name);
			Assert.Equal("New description", stored.Description);
			Assert.Equal(AnalysisBehavior.Ignore, stored.AnalysisBehavior);
			Assert.False(stored.IsEnabled);
		}

		[Fact(DisplayName = "Updating to an occupied code checks the proposed value and preserves both stored groups")]
		public void Update_DuplicateCode_DoesNotPersist()
		{
			var first = Add("EA"); var second = Add("EB");
			var version = second.LoadedVersion;
			second.Code = " ea "; second.Name = "Must not persist";
			var result = _pdsx.BlockGroup.Update(second);
			Assert.Null(result.Value);
			Assert.Equal(nameof(IBlockGroup.Code), Assert.Single(result.Validation.Errors).PropertyName);
			Assert.Equal(first.Id, _pdsx.BlockGroup.GetByCode("EA")!.Id);
			var unchanged = _pdsx.BlockGroup.GetById(second.Id)!;
			Assert.Equal("EB", unchanged.Code);
			Assert.Equal("Group", unchanged.Name);
			Assert.Equal(version, unchanged.LoadedVersion);
		}

		[Fact(DisplayName = "A stale update is rejected while the first committed update remains stored")]
		public void Update_StaleVersion_IsRejected()
		{
			var group = Add("EA");
			var first = _pdsx.BlockGroup.GetById(group.Id)!;
			var second = _pdsx.BlockGroup.GetById(group.Id)!;
			first.Name = "First";
			Assert.True(_pdsx.BlockGroup.Update(first).Validation.IsValid);
			second.Name = "Second";
			var result = _pdsx.BlockGroup.Update(second);
			Assert.False(result.Validation.IsValid); Assert.Null(result.Value);
			Assert.Equal("First", _pdsx.BlockGroup.GetById(group.Id)!.Name);
		}

		[Fact(DisplayName = "Missing versions, nonexistent groups and modified source identities are rejected")]
		public void Update_InvalidIdentity_IsRejected()
		{
			var group = Add("EA");
			var input = new BlockGroup { Id = group.Id, Code = "EA", Name = "Changed" };
			Assert.False(_pdsx.BlockGroup.Update(input).Validation.IsValid);
			input.LoadedVersion = group.LoadedVersion; input.EpcGroupId = Guid.NewGuid();
			var result = _pdsx.BlockGroup.Update(input);
			Assert.Equal(nameof(IBlockGroup.EpcGroupId), Assert.Single(result.Validation.Errors).PropertyName);
			input.EpcGroupId = null; input.Id = Guid.NewGuid();
			Assert.False(_pdsx.BlockGroup.Update(input).Validation.IsValid);
			Assert.Equal("Group", _pdsx.BlockGroup.GetById(group.Id)!.Name);
		}

		[Fact(DisplayName = "Invalid updates leave stored values and versions unchanged")]
		public void Update_InvalidValues_DoNotPersist()
		{
			var group = Add("EA"); var version = group.LoadedVersion;
			group.Name = ""; group.AnalysisBehavior = (AnalysisBehavior)999;
			Assert.False(_pdsx.BlockGroup.Update(group).Validation.IsValid);
			var stored = _pdsx.BlockGroup.GetById(group.Id)!;
			Assert.Equal("Group", stored.Name);
			Assert.Equal(AnalysisBehavior.Unspecified, stored.AnalysisBehavior);
			Assert.Equal(version, stored.LoadedVersion);
		}

		[Fact(DisplayName = "A competing insert after duplicate validation is rejected by the unique database index")]
		public void Create_Race_DoesNotOverwriteWinner()
		{
			var database = new DatabaseAccess(DatabaseConnectionStrings.Create(_path));
			var repository = new BlockGroupRepository(new Read(database),
				new Create(database, () => Add("EA")), new Update(database));
			var result = repository.Create("EA", "Losing insert");
			Assert.False(result.Validation.IsValid); Assert.Null(result.Value);
			Assert.Equal("Group", Assert.Single(_pdsx.BlockGroup.GetAll()).Name);
		}

		[Fact(DisplayName = "The repository retains project customizations across PDSX reinitialization")]
		public void Reinitialize_PreservesChanges()
		{
			var group = Add("EA"); group.Name = "Customized"; group.IsEnabled = false;
			Assert.True(_pdsx.BlockGroup.Update(group).Validation.IsValid);
			var reopened = new DataAccessInitializer().InitializePdsx(_path);
			var stored = Assert.Single(reopened.BlockGroup.GetAll());
			Assert.Equal(group.Id, stored.Id); Assert.Equal("Customized", stored.Name); Assert.False(stored.IsEnabled);
		}

		[Fact(DisplayName = "PDSX group repositories stay bound to their own project databases")]
		public void Repositories_AreProjectScoped()
		{
			var first = Add("EA");

			var otherPath = Path.Combine(_directory, "Other.pdsx");
			new DataAccessInitializer().Initialize(otherPath, typeof(BlockGroup));
			var other = new DataAccessInitializer().InitializePdsx(otherPath);

			var second = other.BlockGroup.Create("EA", "Other project");
			Assert.True(second.Validation.IsValid);
			Assert.NotEqual(first.Id, second.Value!.Id);
			Assert.Equal("Group", _pdsx.BlockGroup.GetByCode("EA")!.Name);
			Assert.Equal("Other project", other.BlockGroup.GetByCode("EA")!.Name);
			Assert.Null(_pdsx.BlockGroup.GetById(second.Value.Id));
			Assert.Null(other.BlockGroup.GetById(first.Id));
		}

		private IBlockGroup Add(string code)
		{
			var result = _pdsx.BlockGroup.Create(code, "Group");
			Assert.True(result.Validation.IsValid, string.Join("; ", result.Validation.Errors.Select(x => x.ErrorMessage)));
			return result.Value!;
		}

		public void Dispose()
		{
			if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
		}
	}
}
