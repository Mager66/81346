using ELPROCAD.DataAccess.Contracts.PDSX.BlockGroups;
using ELPROCAD.DataAccess.Models.PDSX.BlockGroups;
using ELPROCAD.DataAccess.Repositories.PDSX;
using Xunit;

namespace ELPROCAD.DataAccess.Tests.Database
{
	public sealed class BlockGroupFixedTests : IDisposable
	{
		private readonly string _directory = Path.Combine(Path.GetTempPath(), "ELPROCAD.BlockGroupFixedTests", Guid.NewGuid().ToString("N"));
		private readonly string _path;
		private readonly IPdsxRepository _repository;

		public BlockGroupFixedTests()
		{
			_path = Path.Combine(_directory, "Project.pdsx");
			_repository = new DataAccessInitializer().InitializePdsx(_path);
		}

		[Fact(DisplayName = "The JSON catalogue uses ASCII primary names and preserves Swedish localized names")]
		public void Catalogue_PreservesNamesAndFixedFlags()
		{
			var groups = _repository.BlockGroup.GetAll();
			Assert.Equal(175, groups.Count(x => x.Fixed));
			Assert.Equal(50, groups.Count(x => !x.Fixed));
			Assert.All(groups, group =>
			{
				Assert.All(group.Name, character => Assert.InRange((int)character, 32, 126));
				Assert.False(string.IsNullOrWhiteSpace(group.NativeNames["sv-SE"]));
				Assert.Equal(group.Name != "User-defined", group.Fixed);
			});
			var emergencyStop = _repository.BlockGroup.GetByCode("1B")!;
			Assert.Equal("Emergency stop", emergencyStop.Name);
			Assert.Equal("Nödstopp", emergencyStop.NativeNames["sv-SE"]);
			Assert.True(_repository.BlockGroup.GetByCode("25")!.Fixed);
			Assert.True(_repository.BlockGroup.GetByCode("9E")!.Fixed);
		}

		[Fact(DisplayName = "A fixed group rejects code changes without persisting other edits")]
		public void FixedCode_IsProtected()
		{
			var group = _repository.BlockGroup.GetByCode("1B")!;
			var version = group.LoadedVersion;
			group.Code = "CHANGED";
			group.AnalysisBehavior = AnalysisBehavior.Ignore;
			var result = _repository.BlockGroup.Update(group);
			Assert.Null(result.Value);
			Assert.Equal(nameof(IBlockGroup.Code), Assert.Single(result.Validation.Errors).PropertyName);
			var stored = _repository.BlockGroup.GetById(group.Id)!;
			Assert.Equal("1B", stored.Code);
			Assert.Equal(AnalysisBehavior.Unspecified, stored.AnalysisBehavior);
			Assert.Equal(version, stored.LoadedVersion);
		}

		[Fact(DisplayName = "A fixed group rejects primary name changes")]
		public void FixedName_IsProtected()
		{
			var group = _repository.BlockGroup.GetByCode("1B")!;
			var version = group.LoadedVersion;
			group.Name = "Changed";
			var result = _repository.BlockGroup.Update(group);
			Assert.Null(result.Value);
			Assert.Equal(nameof(IBlockGroup.Name), Assert.Single(result.Validation.Errors).PropertyName);
			var stored = _repository.BlockGroup.GetById(group.Id)!;
			Assert.Equal("Emergency stop", stored.Name);
			Assert.Equal(version, stored.LoadedVersion);
		}

		[Fact(DisplayName = "Fixed groups allow analysis changes and retain their lock and translations after reinitialization")]
		public void FixedBehavior_CanBeChanged()
		{
			var group = _repository.BlockGroup.GetByCode("1B")!;
			group.AnalysisBehavior = AnalysisBehavior.EngineeringObject;
			group.Description = "Project-specific behavior";
			group.IsEnabled = false;
			var result = _repository.BlockGroup.Update(group);
			Assert.True(result.Validation.IsValid);
			var reopened = new DataAccessInitializer().InitializePdsx(_path);
			var stored = reopened.BlockGroup.GetById(group.Id)!;
			Assert.True(stored.Fixed);
			Assert.Equal("Emergency stop", stored.Name);
			Assert.Equal("Nödstopp", stored.NativeNames["sv-SE"]);
			Assert.Equal(AnalysisBehavior.EngineeringObject, stored.AnalysisBehavior);
			Assert.Equal("Project-specific behavior", stored.Description);
			Assert.False(stored.IsEnabled);
			Assert.Equal(result.Value!.LoadedVersion, stored.LoadedVersion);
		}

		[Fact(DisplayName = "User-defined groups allow code and name changes")]
		public void UserDefinedGroup_CanBeRenamed()
		{
			var group = _repository.BlockGroup.GetByCode("EA")!;
			Assert.False(group.Fixed);
			group.Code = "CUSTOM";
			group.Name = "Custom equipment";
			var result = _repository.BlockGroup.Update(group);
			Assert.True(result.Validation.IsValid);
			Assert.False(result.Value!.Fixed);
			Assert.Equal(group.Id, _repository.BlockGroup.GetByCode("CUSTOM")!.Id);
			Assert.Equal("Custom equipment", result.Value.Name);
			Assert.Empty(_repository.BlockGroup.Create("LOCAL", "Local equipment").Value!.NativeNames);
		}

		[Fact(DisplayName = "A caller cannot bypass the persisted fixed flag or overwrite localized names")]
		public void PersistedFlag_IsAuthoritative()
		{
			var group = (BlockGroup)_repository.BlockGroup.GetByCode("1B")!;
			group.Fixed = false;
			group.Name = "Changed";
			Assert.False(_repository.BlockGroup.Update(group).Validation.IsValid);

			group.Name = "Emergency stop";
			group.NativeNamesJson = "{}";
			group.AnalysisBehavior = AnalysisBehavior.Ignore;
			var result = _repository.BlockGroup.Update(group);
			Assert.True(result.Validation.IsValid);
			Assert.True(result.Value!.Fixed);
			Assert.Equal("Nödstopp", result.Value.NativeNames["sv-SE"]);
		}

		public void Dispose()
		{
			if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
		}
	}
}
