using DevExpress.Xpo;
using ELPROCAD.DataAccess.Contracts.PDSX.BlockGroups;
using ELPROCAD.DataAccess.Database;
using ELPROCAD.DataAccess.Models.PDSX.BlockGroups;
using ELPROCAD.DataAccess.Validation.PDSX.BlockGroups;
using Xunit;

namespace ELPROCAD.DataAccess.Tests.Database.BlockGroups
{
	public sealed class BlockGroupTests : IDisposable
	{
		private readonly string _directory = Path.Combine(Path.GetTempPath(), "ELPROCAD.BlockGroupTests", Guid.NewGuid().ToString("N"));
		private readonly string _path;
		private readonly DatabaseAccess _database;
		private readonly BlockGroupValidator _validator = new();

		public BlockGroupTests()
		{
			_path = Path.Combine(_directory, "Project.pdsx");
			// Model tests supply their own groups without the default catalogue.
			new DataAccessInitializer().Initialize(_path, typeof(BlockGroup));
			_database = new DatabaseAccess(DatabaseConnectionStrings.Create(_path));
		}

		[Fact(DisplayName = "A block group retains its project identity, source identity and behavior after reinitialization")]
		public void Reinitialize_PreservesGroup()
		{
			var group = Group("3C");
			group.EpcGroupId = Guid.NewGuid();
			group.Name = "Signal designation";
			group.Description = "Project-specific description";
			group.AnalysisBehavior = AnalysisBehavior.SignalReference;
			group.IsEnabled = false;
			Save(group);
			new DataAccessInitializer().InitializePdsx(_path);
			_database.Execute(uow => {
				var stored = uow.GetObjectByKey<BlockGroup>(group.Id);
				Assert.NotNull(stored);
				Assert.Equal(group.EpcGroupId, stored.EpcGroupId);
				Assert.Equal("3C", stored.Code);
				Assert.Equal(group.Name, stored.Name);
				Assert.Equal(group.Description, stored.Description);
				Assert.Equal(AnalysisBehavior.SignalReference, stored.AnalysisBehavior);
				Assert.False(stored.IsEnabled);
				Assert.Single(new XPQuery<BlockGroup>(uow).ToList());
			});
		}

		[Fact(DisplayName = "All declared analysis behaviors round-trip through VistaDB as typed enum values")]
		public void EnumValues_RoundTrip()
		{
			Assert.Equal(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 }, new[] {
				(int)AnalysisBehavior.Unspecified, (int)AnalysisBehavior.EngineeringObject,
				(int)AnalysisBehavior.SignalReference, (int)AnalysisBehavior.ContactReference,
				(int)AnalysisBehavior.ConnectionJunction, (int)AnalysisBehavior.SheetDefinition,
				(int)AnalysisBehavior.GridDefinition, (int)AnalysisBehavior.StructureBoundary,
				(int)AnalysisBehavior.Ignore });
			foreach (AnalysisBehavior behavior in Enum.GetValues(typeof(AnalysisBehavior)))
			{
				var group = Group(((int)behavior).ToString());
				group.AnalysisBehavior = behavior;
				Save(group);
				_database.Execute(u => Assert.Equal(behavior, u.GetObjectByKey<BlockGroup>(group.Id).AnalysisBehavior));
			}
		}

		[Fact(DisplayName = "Group codes are trimmed, case normalized and uniquely enforced by the database")]
		public void Code_IsUnique()
		{
			Save(Group(" ea "));
			var error = Assert.ThrowsAny<Exception>(() => Save(Group("EA")));
			Assert.True(VistaDbErrors.IsDuplicateKey(error));
			_database.Execute(u => Assert.Equal("EA", new XPQuery<BlockGroup>(u).Single().Code));
		}

		[Fact(DisplayName = "Multiple project-created groups can exist without an ELPROCAD source identity")]
		public void CustomGroups_AllowNullSource()
		{
			Save(Group("EA")); Save(Group("EB"));
			_database.Execute(u => {
				var groups = new XPQuery<BlockGroup>(u).ToList();
				Assert.Equal(2, groups.Count);
				Assert.All(groups, x => Assert.Null(x.EpcGroupId));
			});
		}

		[Fact(DisplayName = "New groups have an explicit unspecified behavior rather than an implicit apparatus role")]
		public void Defaults_AreExplicit()
		{
			var group = Group("EA");
			Assert.True(group.IsEnabled);
			Assert.Equal(AnalysisBehavior.Unspecified, group.AnalysisBehavior);
			Assert.True(_validator.Validate(group).IsValid);
		}

		[Fact(DisplayName = "Invalid source identities and undefined enum values are rejected before persistence")]
		public void InvalidReferences_AreRejected()
		{
			var group = Group("EA");
			group.EpcGroupId = Guid.Empty;
			Assert.Equal(nameof(group.EpcGroupId), Assert.Single(_validator.Validate(group).Errors).PropertyName);
			group.EpcGroupId = null;
			group.AnalysisBehavior = (AnalysisBehavior)999;
			Assert.Equal(nameof(group.AnalysisBehavior), Assert.Single(_validator.Validate(group).Errors).PropertyName);
		}

		[Fact(DisplayName = "Required group text and storage lengths are validated")]
		public void TextRules_AreValidated()
		{
			var group = Group(" ");
			Assert.Equal(nameof(group.Code), Assert.Single(_validator.Validate(group).Errors).PropertyName);
			group.Code = new string('A', 33);
			Assert.Equal(nameof(group.Code), Assert.Single(_validator.Validate(group).Errors).PropertyName);
			group.Code = "EA";
			group.Name = " ";
			Assert.Equal(nameof(group.Name), Assert.Single(_validator.Validate(group).Errors).PropertyName);
			group.Name = new string('A', 129);
			Assert.Equal(nameof(group.Name), Assert.Single(_validator.Validate(group).Errors).PropertyName);
			group.Name = "Custom";
			group.Description = new string('A', 1025);
			Assert.Equal(nameof(group.Description), Assert.Single(_validator.Validate(group).Errors).PropertyName);
		}

		[Fact(DisplayName = "A project customization does not affect a group with the same source identity in another PDSX")]
		public void Projects_AreIsolated()
		{
			var first = Group("EA"); first.EpcGroupId = Guid.NewGuid(); Save(first);
			var secondPath = Path.Combine(_directory, "Other.pdsx");
			new DataAccessInitializer().Initialize(secondPath, typeof(BlockGroup));
			var other = new DatabaseAccess(DatabaseConnectionStrings.Create(secondPath));
			var copy = Group("EA"); copy.EpcGroupId = first.EpcGroupId;
			other.Execute(u => { u.Save(copy); u.CommitChanges(); });
			_database.Execute(u => { var stored = u.GetObjectByKey<BlockGroup>(first.Id); stored.Name = "Customized"; u.Save(stored); u.CommitChanges(); });
			other.Execute(u => {
				var stored = u.GetObjectByKey<BlockGroup>(copy.Id);
				Assert.Equal("Custom group", stored.Name);
				Assert.Equal(first.EpcGroupId, stored.EpcGroupId);
				Assert.NotEqual(first.Id, stored.Id);
			});
		}

		[Fact(DisplayName = "A stale session cannot overwrite a committed group customization")]
		public void ConcurrentUpdate_IsRejected()
		{
			var group = Group("EA"); Save(group);
			_database.Execute(first => {
				var stale = first.GetObjectByKey<BlockGroup>(group.Id);
				_database.Execute(second => {
					var current = second.GetObjectByKey<BlockGroup>(group.Id);
					current.Name = "First committed change";
					second.Save(current); second.CommitChanges();
				});
				stale.Name = "Stale change";
				first.Save(stale);
				Assert.Throws<DevExpress.Xpo.DB.Exceptions.LockingException>(() => first.CommitChanges());
			});
			_database.Execute(u => Assert.Equal("First committed change", u.GetObjectByKey<BlockGroup>(group.Id).Name));
		}

		private static BlockGroup Group(string code) => new() { Code = code, Name = "Custom group" };

		private void Save(BlockGroup group)
		{
			var validation = _validator.Validate(group);
			Assert.True(validation.IsValid, string.Join("; ", validation.Errors.Select(x => x.ErrorMessage)));
			_database.Execute(u => { u.Save(group); u.CommitChanges(); });
		}

		public void Dispose()
		{
			if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
		}
	}
}
