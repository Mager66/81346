using ELPROCAD.DataAccess.Contracts.MDBX.Aspects;
using FluentValidation.Results;

namespace ELPROCAD.DataAccess.Repositories.MDBX.Aspects
{
	public interface IFunctionRepository
	{
		/// <summary>
		/// Finds a function by its identifier.
		/// </summary>
		IFunction? GetById(Guid id);

		/// <summary>
		/// Returns root functions for a project, ordered by designation.
		/// </summary>
		IReadOnlyList<IFunction> GetRoots(Guid projectId);

		/// <summary>
		/// Returns the immediate children of a function, ordered by designation.
		/// </summary>
		IReadOnlyList<IFunction> GetChildren(Guid parentId);

		/// <summary>
		/// Returns all project functions ordered by depth and designation.
		/// </summary>
		IReadOnlyList<IFunction> GetByProjectId(Guid projectId);

		/// <summary>
		/// Creates a root or child function and calculates its depth.
		/// </summary>
		(IFunction? Value, ValidationResult Validation) Create(
			Guid projectId,
			string designation,
			Guid? parentId = null);

		/// <summary>
		/// Updates a function's designation using its originally loaded version.
		/// Structural references are preserved.
		/// </summary>
		(IFunction? Value, ValidationResult Validation) Update(IFunction entity);

		/// <summary>
		/// Deletes an unused leaf function using its originally loaded version.
		/// </summary>
		ValidationResult Delete(IFunction entity);

		/// <summary>
		/// Assigns or clears the object representing this function node.
		/// The object's own aspect memberships remain unchanged.
		/// </summary>
		(IFunction? Value, ValidationResult Validation) SetRepresentingObject(
			IFunction location,
			Guid? objectId);

		/// <summary>
		/// Moves a function and its descendants beneath another function.
		/// A null parent moves the function to the root level.
		/// </summary>
		(IFunction? Value, ValidationResult Validation) Move(
			IFunction location,
			Guid? parentId);

		/// <summary>
		/// Changes an existing function's designation path while preserving its identity.
		/// Missing parents are created and unused previous ancestors are removed.
		/// All changes are committed in one transaction.
		/// </summary>
		(IFunction? Value, ValidationResult Validation) ChangePath(
			IFunction location,
			IReadOnlyList<string> targetLevels);
	}
}
