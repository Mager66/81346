
#if BRX_APP
using AcDb = Teigha.DatabaseServices;
using AcEd = Bricscad.EditorInput;
using AcGe = Teigha.Geometry;
using AcGi = Teigha.GraphicsInterface;
#endif

namespace ELPROCAD.CAD.Commands.Utils
{
	internal sealed class BoxJig : AcEd.DrawJig
	{
		private readonly AcGe.Point3d _topLeft;
		private readonly AcDb.ObjectId _lineTypeId;

		internal AcGe.Point3d LowerRight { get; private set; }

		internal bool HasValidCorner => LowerRight.X > _topLeft.X && LowerRight.Y < _topLeft.Y;

		internal BoxJig(AcGe.Point3d topLeft, AcDb.ObjectId lineTypeId)
		{
			_topLeft = topLeft;
			_lineTypeId = lineTypeId;
			LowerRight = topLeft;
		}

		protected override AcEd.SamplerStatus Sampler(AcEd.JigPrompts prompts)
		{
			var options = new AcEd.JigPromptPointOptions("\nSpecify lower-right corner: ")
			{
				UserInputControls = AcEd.UserInputControls.Accept3dCoordinates
			};

			var result=prompts.AcquirePoint(options);
			if (result.Status != AcEd.PromptStatus.OK)
				return AcEd.SamplerStatus.Cancel;

			// Keep the preview in the same XY plane as the anchor.
			var corner = new AcGe.Point3d(result.Value.X, result.Value.Y, _topLeft.Z);

			if (corner.Equals(LowerRight))
				return AcEd.SamplerStatus.NoChange;

			LowerRight = corner;

			return AcEd.SamplerStatus.OK;
		}

		protected override bool WorldDraw(AcGi.WorldDraw worldDraw)
		{
			if (!HasValidCorner)
				return true;

			var vertices = new AcGe.Point3dCollection(new[]
			{
				_topLeft,
				new AcGe.Point3d(LowerRight.X, _topLeft.Y, _topLeft.Z),
				LowerRight,
				new AcGe.Point3d(_topLeft.X, LowerRight.Y, _topLeft.Z),
				_topLeft
			});

			worldDraw.SubEntityTraits.LineType = _lineTypeId;
			worldDraw.Geometry.Polyline(points: vertices, normal: AcGe.Vector3d.ZAxis, subEntityMarker: IntPtr.Zero);

			return true;
		}
	}
}
