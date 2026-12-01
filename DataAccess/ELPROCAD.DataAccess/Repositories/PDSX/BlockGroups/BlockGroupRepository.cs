using DevExpress.Xpo;
using ELPROCAD.DataAccess.Contracts.PDSX.BlockGroups;
using ELPROCAD.DataAccess.CRUD;
using ELPROCAD.DataAccess.Models.PDSX.BlockGroups;
using ELPROCAD.DataAccess.Validation;
using ELPROCAD.DataAccess.Validation.PDSX.BlockGroups;
using FluentValidation.Results;

namespace ELPROCAD.DataAccess.Repositories.PDSX.BlockGroups
{
	internal sealed class BlockGroupRepository : IBlockGroupRepository
	{
		private readonly Read _read;
		private readonly Create _create;
		private readonly Update _update;
		private readonly BlockGroupValidator _validator = new();

		internal BlockGroupRepository(Read read, Create create, Update update)
		{
			_read = read ?? throw new ArgumentNullException(nameof(read));
			_create = create ?? throw new ArgumentNullException(nameof(create));
			_update = update ?? throw new ArgumentNullException(nameof(update));
		}

		public IBlockGroup? GetById(Guid id) => _read.GetById<BlockGroup>(id);

		public IBlockGroup? GetByCode(string code)
		{
			// Use the model's normalization so lookup and storage cannot disagree.
			var normalized = new BlockGroup { Code = code }.Code;
			if (normalized.Length == 0) return null;
			return _read.GetAll<BlockGroup>(x => x.Code == normalized).SingleOrDefault();
		}

		public IReadOnlyList<IBlockGroup> GetAll() => _read.GetAll<BlockGroup>()
			.OrderBy(x => x.Code, StringComparer.OrdinalIgnoreCase)
			.Cast<IBlockGroup>().ToList().AsReadOnly();

		public (IBlockGroup? Value, ValidationResult Validation) Create(
			string code, string name,
			AnalysisBehavior analysisBehavior = AnalysisBehavior.Unspecified,
			string description = "", bool isEnabled = true, Guid? epcGroupId = null)
		{
			var input = new BlockGroup
			{
				Code = code,
				Name = name,
				AnalysisBehavior = analysisBehavior,
				Description = description,
				IsEnabled = isEnabled,
				EpcGroupId = epcGroupId
			};
			var result = _create.New(input, x => _validator.Validate(x), CopyNewGroup, ValidateUniqueCode);
			return (result.Value, result.Validation);
		}

		public (IBlockGroup? Value, ValidationResult Validation) Update(IBlockGroup entity)
		{
			if (entity == null) throw new ArgumentNullException(nameof(entity));
			var input = new BlockGroup
			{
				Id = entity.Id,
				LoadedVersion = entity.LoadedVersion,
				Code = entity.Code,
				Name = entity.Name,
				Description = entity.Description,
				AnalysisBehavior = entity.AnalysisBehavior,
				IsEnabled = entity.IsEnabled,
				EpcGroupId = entity.EpcGroupId
			};
			var result = _update.Save(input, x => _validator.Validate(x), CopySettings,
				(uow, existing) =>
				{
					if (input.EpcGroupId != existing.EpcGroupId)
						return ValidationResults.Failure(nameof(IBlockGroup.EpcGroupId),
							"The ELPROCAD source group identity cannot be changed by a project update.");

					// Use the persisted flag; a caller cannot unlock a fixed group.
					if (existing.Fixed && input.Code != existing.Code)
						return ValidationResults.Failure(
							nameof(IBlockGroup.Code),
							"The code of a fixed group cannot be changed.");

					if (existing.Fixed && input.Name != existing.Name)
						return ValidationResults.Failure(
							nameof(IBlockGroup.Name),
							"The name of a fixed group cannot be changed.");

					// Update supplies the stored instance here; validate the proposed code instead.
					return ValidateUniqueCode(uow, input);
				});
			return (result.Value, result.Validation);
		}

		private static ValidationResult ValidateUniqueCode(UnitOfWork uow, BlockGroup input) =>
		  new XPQuery<BlockGroup>(uow).Any(x => x.Code == input.Code && x.Id != input.Id)
			  ? ValidationResults.Failure(nameof(IBlockGroup.Code), "The group code is already in use.")
			  : new ValidationResult();

		private static void CopyNewGroup(UnitOfWork uow, BlockGroup source, BlockGroup target)
		{
			target.Id = source.Id;
			target.EpcGroupId = source.EpcGroupId;
			CopySettings(uow, source, target);
		}

		private static void CopySettings(UnitOfWork uow, BlockGroup source, BlockGroup target)
		{
			target.Code = source.Code;
			target.Name = source.Name;
			target.Description = source.Description;
			target.AnalysisBehavior = source.AnalysisBehavior;
			target.IsEnabled = source.IsEnabled;
		}
	}
}
