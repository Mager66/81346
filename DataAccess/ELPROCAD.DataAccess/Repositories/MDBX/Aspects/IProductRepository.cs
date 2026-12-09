using ELPROCAD.DataAccess.Contracts.MDBX.Aspects;
using FluentValidation.Results;

namespace ELPROCAD.DataAccess.Repositories.MDBX.Aspects
{
	public interface IProductRepository
	{
		/// <summary>
		/// Finds a location by its identifier.
		/// </summary>
		IProduct? GetById(Guid id);

		/// <summary>
		/// Returns root locations for a project, ordered by designation.
		/// </summary>
		IReadOnlyList<IProduct> GetRoots(Guid projectId);

		/// <summary>
		/// Returns the immediate children of a location, ordered by designation.
		/// </summary>
		IReadOnlyList<IProduct> GetChildren(Guid parentId);

		/// <summary>
		/// Returns all project locations ordered by depth and designation.
		/// </summary>
		IReadOnlyList<IProduct> GetByProjectId(Guid projectId);

		/// <summary>
		/// Creates a root or child location and calculates its depth.
		/// </summary>
		(IProduct? Value, ValidationResult Validation) Create(
			Guid projectId,
			string designation,
			Guid? parentId = null);

		/// <summary>
		/// Updates a location's designation using its originally loaded version.
		/// Structural references are preserved.
		/// </summary>
		(IProduct? Value, ValidationResult Validation) Update(IProduct entity);

		/// <summary>
		/// Deletes an unused leaf location using its originally loaded version.
		/// </summary>
		ValidationResult Delete(IProduct entity);

		/// <summary>
		/// Assigns or clears the object representing this location node.
		/// The object's own aspect memberships remain unchanged.
		/// </summary>
		(IProduct? Value, ValidationResult Validation) SetRepresentingObject(
			IProduct location,
			Guid? objectId);

		/// <summary>
		/// Moves a location and its descendants beneath another location.
		/// A null parent moves the location to the root level.
		/// </summary>
		(IProduct? Value, ValidationResult Validation) Move(
			IProduct location,
			Guid? parentId);

		/// <summary>
		/// Changes an existing location's designation path while preserving its identity.
		/// Missing parents are created and unused previous ancestors are removed.
		/// All changes are committed in one transaction.
		/// </summary>
		(IProduct? Value, ValidationResult Validation) ChangePath(
			IProduct location,
			IReadOnlyList<string> targetLevels);
	}
}
