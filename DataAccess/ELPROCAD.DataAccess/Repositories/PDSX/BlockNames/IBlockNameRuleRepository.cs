using ELPROCAD.DataAccess.Contracts.PDSX.BlockGroups;
using ELPROCAD.DataAccess.Contracts.PDSX.BlockNames;
using FluentValidation.Results;

namespace ELPROCAD.DataAccess.Repositories.PDSX.BlockNames
{
	public interface IBlockNameRuleRepository
	{
		IBlockNameRule? GetById(Guid id);

		/// <summary>Returns all rules, including disabled rules, ordered by descending priority.</summary>
		IReadOnlyList<IBlockNameRule> GetAll();

		(IBlockNameRule? Value, ValidationResult Validation) Create(
			string name, string pattern, int priority,
			AnalysisBehavior analysisBehavior, bool isEnabled = true);

		/// <summary>Updates a rule using its original loaded version.</summary>
		(IBlockNameRule? Value, ValidationResult Validation) Update(IBlockNameRule entity);
	}
}
