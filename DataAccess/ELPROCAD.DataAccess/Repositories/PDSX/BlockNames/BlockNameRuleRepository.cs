using DevExpress.Xpo;
using ELPROCAD.DataAccess.Contracts.PDSX.BlockGroups;
using ELPROCAD.DataAccess.Contracts.PDSX.BlockNames;
using ELPROCAD.DataAccess.CRUD;
using ELPROCAD.DataAccess.Models.PDSX.BlockNames;
using ELPROCAD.DataAccess.Validation.PDSX.BlockNames;
using FluentValidation.Results;

namespace ELPROCAD.DataAccess.Repositories.PDSX.BlockNames
{
	internal sealed class BlockNameRuleRepository : IBlockNameRuleRepository
	{
		private readonly Read _read;
		private readonly Create _create;
		private readonly Update _update;
		private readonly BlockNameRuleValidator _validator = new();

		internal BlockNameRuleRepository(Read read, Create create, Update update)
		{
			_read = read ?? throw new ArgumentNullException(nameof(read));
			_create = create ?? throw new ArgumentNullException(nameof(create));
			_update = update ?? throw new ArgumentNullException(nameof(update));
		}

		public IBlockNameRule? GetById(Guid id) => _read.GetById<BlockNameRule>(id);

		public IReadOnlyList<IBlockNameRule> GetAll() => _read.GetAll<BlockNameRule>()
			.OrderByDescending(x => x.Priority)
			.ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
			.ThenBy(x => x.Id)
			.Cast<IBlockNameRule>().ToList().AsReadOnly();

		public (IBlockNameRule? Value, ValidationResult Validation) Create(
		   string name, string pattern, int priority,
		   AnalysisBehavior analysisBehavior, bool isEnabled = true)
		{
			var input = new BlockNameRule
			{
				Name = name,
				Pattern = pattern,
				Priority = priority,
				AnalysisBehavior = analysisBehavior,
				IsEnabled = isEnabled
			};
			var result = _create.New(input, x => _validator.Validate(x), CopyNewRule);
			return (result.Value, result.Validation);
		}

		public (IBlockNameRule? Value, ValidationResult Validation) Update(IBlockNameRule entity)
		{
			if (entity == null) throw new ArgumentNullException(nameof(entity));
			var input = new BlockNameRule
			{
				Id = entity.Id,
				LoadedVersion = entity.LoadedVersion,
				Name = entity.Name,
				Pattern = entity.Pattern,
				Priority = entity.Priority,
				AnalysisBehavior = entity.AnalysisBehavior,
				IsEnabled = entity.IsEnabled
			};
			var result = _update.Save(input, x => _validator.Validate(x), CopySettings);
			return (result.Value, result.Validation);
		}

		private static void CopyNewRule(UnitOfWork uow, BlockNameRule source, BlockNameRule target)
		{
			target.Id = source.Id;
			CopySettings(uow, source, target);
		}
		private static void CopySettings(UnitOfWork uow, BlockNameRule source, BlockNameRule target)
		{
			target.Name = source.Name;
			target.Pattern = source.Pattern;
			target.Priority = source.Priority;
			target.AnalysisBehavior = source.AnalysisBehavior;
			target.IsEnabled = source.IsEnabled;
		}
	}
}
