namespace ELPROCAD.DataAccess.Contracts.PDSX.BlockGroups
{
	/// <summary>Persisted analysis behavior. Never renumber or reuse existing values.</summary>
	public enum AnalysisBehavior
	{
		Unspecified = 0,
		EngineeringObject = 1,
		SignalReference = 2,
		ContactReference = 3,
		ConnectionJunction = 4,
		SheetDefinition = 5,
		GridDefinition = 6,
		StructureBoundary = 7,
		Ignore = 8,
		PhysicalMember = 9
	}
}
