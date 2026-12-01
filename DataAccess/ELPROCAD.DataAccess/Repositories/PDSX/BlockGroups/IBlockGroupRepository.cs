using ELPROCAD.DataAccess.Contracts.PDSX.BlockGroups;
using FluentValidation.Results;

namespace ELPROCAD.DataAccess.Repositories.PDSX.BlockGroups
{
	public interface IBlockGroupRepository
	{
		IBlockGroup? GetById(Guid id);

		/// <summary>Finds a group using the same code normalization as persistence.</summary>
		IBlockGroup? GetByCode(string code);

		/// <summary>Returns all groups, including disabled groups, ordered by code.</summary>
		IReadOnlyList<IBlockGroup> GetAll();

		(IBlockGroup? Value, ValidationResult Validation) Create(
			string code, string name,
			AnalysisBehavior analysisBehavior = AnalysisBehavior.Unspecified,
			string description = "", bool isEnabled = true, Guid? epcGroupId = null);

		/// <summary>Updates project settings using the loaded version; the source identity is preserved.</summary>
		(IBlockGroup? Value, ValidationResult Validation) Update(IBlockGroup entity);
	}
}
