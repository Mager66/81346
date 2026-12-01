using ELPROCAD.DataAccess.Analysis.BlockNames;
using ELPROCAD.DataAccess.Contracts.PDSX.BlockGroups;
using ELPROCAD.DataAccess.Contracts.PDSX.BlockNames;
using ELPROCAD.DataAccess.Models.PDSX.BlockGroups;
using ELPROCAD.DataAccess.Models.PDSX.BlockNames;
using Xunit;

namespace ELPROCAD.DataAccess.Tests.Database
{
	public sealed class BlockNameClassifierTests : IDisposable
	{
		private readonly string _directory = Path.Combine(Path.GetTempPath(), "ELPROCAD.BlockNameClassifierTests", Guid.NewGuid().ToString("N"));

		[Fact(DisplayName = "Classification uses configured EPCB groups without inferring behavior from their names")]
		public void Groups_ControlFallback()
		{
			var classifier = BlockNameClassification.Create(new[]
			{
				Group("OS", AnalysisBehavior.EngineeringObject),
				Group("3C", AnalysisBehavior.SignalReference),
				Group("10", AnalysisBehavior.Unspecified)
			}, Array.Empty<IBlockNameRule>());
			Assert.Equal(AnalysisBehavior.EngineeringObject, classifier.Resolve("epcbaos0"));
			Assert.Equal(AnalysisBehavior.SignalReference, classifier.Resolve("EPCBA3C0"));
			Assert.Equal(AnalysisBehavior.Unspecified, classifier.Resolve("EPCBA100"));
			Assert.Equal(AnalysisBehavior.Unspecified, classifier.Resolve("EPCBAZZ0"));
			Assert.Equal(AnalysisBehavior.Unspecified, classifier.Resolve("EPCB"));
			Assert.Equal(AnalysisBehavior.Unspecified, classifier.Resolve("OTHEROS0"));
		}

		[Fact(DisplayName = "Explicit variants override group fallback and support non-EPCB names")]
		public void Variants_TakePrecedence()
		{
			var disabledGroup = Group("05", AnalysisBehavior.EngineeringObject);
			disabledGroup.IsEnabled = false;
			var classifier = BlockNameClassification.Create(new[] { disabledGroup }, new[]
			{
				Rule("EPCBI*", 100, AnalysisBehavior.ContactReference),
				Rule("COMPANY_CONTACT_*", 100, AnalysisBehavior.ContactReference)
			});
			Assert.Equal(AnalysisBehavior.ContactReference, classifier.Resolve("EPCBI05C"));
			Assert.Equal(AnalysisBehavior.Ignore, classifier.Resolve("EPCBA05C"));
			Assert.Equal(AnalysisBehavior.ContactReference, classifier.Resolve("COMPANY_CONTACT_NEW"));
		}

		[Fact(DisplayName = "Disabled variants fall back to the configured group")]
		public void DisabledVariant_UsesGroup()
		{
			var rule = Rule("EPCB*", 10, AnalysisBehavior.Ignore);
			rule.IsEnabled = false;
			var classifier = BlockNameClassification.Create(new[] { Group("3C", AnalysisBehavior.SignalReference) }, new[] { rule });
			Assert.Equal(AnalysisBehavior.SignalReference, classifier.Resolve("EPCBA3C0"));
		}

		[Fact(DisplayName = "Classification snapshots do not retain mutable project settings")]
		public void Snapshot_CopiesBothGroupsAndRules()
		{
			var group = Group("OS", AnalysisBehavior.EngineeringObject);
			var rule = Rule("CUSTOM*", 10, AnalysisBehavior.ContactReference);
			var classifier = BlockNameClassification.Create(new[] { group }, new[] { rule });
			group.AnalysisBehavior = AnalysisBehavior.Ignore;
			group.IsEnabled = false;
			rule.AnalysisBehavior = AnalysisBehavior.Ignore;
			Assert.Equal(AnalysisBehavior.EngineeringObject, classifier.Resolve("EPCBAOS0"));
			Assert.Equal(AnalysisBehavior.ContactReference, classifier.Resolve("CUSTOM1"));
		}

		[Fact(DisplayName = "Ambiguous variants fail instead of falling back to the group")]
		public void Ambiguity_IsNotHidden()
		{
			var classifier = BlockNameClassification.Create(new[] { Group("OS", AnalysisBehavior.EngineeringObject) },
				new[] { Rule("EPCB*", 10, AnalysisBehavior.Ignore), Rule("*OS*", 10, AnalysisBehavior.ContactReference) });
			Assert.Throws<InvalidOperationException>(() => classifier.Resolve("EPCBAOS0"));
		}

		[Fact(DisplayName = "A PDSX snapshot recognizes signals, references and grids while unconfigured apparatus remains unspecified")]
		public void ProjectDefaults_AreUsedWithoutAnImplicitApparatusFallback()
		{
			var repository = new DataAccessInitializer().InitializePdsx(Path.Combine(_directory, "Project.pdsx"));
			var classifier = BlockNameClassification.Create(repository.BlockGroup.GetAll(), repository.BlockNameRule.GetAll());
			Assert.Equal(AnalysisBehavior.SignalReference, classifier.Resolve("EPCBA3C0"));
			Assert.Equal(AnalysisBehavior.SignalReference, classifier.Resolve("EPCBI3C0"));
			Assert.Equal(AnalysisBehavior.ContactReference, classifier.Resolve("EPCBI_NEW"));
			Assert.Equal(AnalysisBehavior.GridDefinition, classifier.Resolve("EPCB_GRID_X"));
			Assert.Equal(AnalysisBehavior.Unspecified, classifier.Resolve("EPCBAOS0"));
			var group = repository.BlockGroup.GetByCode("OS")!;
			group.AnalysisBehavior = AnalysisBehavior.EngineeringObject;
			Assert.True(repository.BlockGroup.Update(group).Validation.IsValid);
			Assert.Equal(AnalysisBehavior.Unspecified, classifier.Resolve("EPCBAOS0"));
			var refreshed = BlockNameClassification.Create(repository.BlockGroup.GetAll(), repository.BlockNameRule.GetAll());
			Assert.Equal(AnalysisBehavior.EngineeringObject, refreshed.Resolve("EPCBAOS0"));
		}

		private static BlockGroup Group(string code, AnalysisBehavior behavior) =>
			new() { Code = code, Name = "Test group", AnalysisBehavior = behavior };

		private static BlockNameRule Rule(string pattern, int priority, AnalysisBehavior behavior) =>
			new() { Name = "Test rule", Pattern = pattern, Priority = priority, AnalysisBehavior = behavior };

		public void Dispose()
		{
			if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
		}
	}
}
