using ELPROCAD.APP.Core.AppModel.Commands;
using ELPROCAD.CAD.Library.Analysis.Extraction;
using ELPROCAD.CAD.Library.DataType.Aspects;
using ELPROCAD.View.Resources.ViewModel.Aspects;

namespace ELPROCAD.CAD.Views.UI.ChangeAttribute.ViewModel.Design
{
	internal sealed class EditAttributeDesignModel : EditAttributeViewModel
	{
		public static EditAttributeDesignModel Instance { get; } = new();

		public EditAttributeDesignModel() : base(
			new[]
			{
				new AspectFieldViewModel(AspectKind.Location, "+AK.1"),
				new AspectFieldViewModel(AspectKind.Function, "=KALLE", isEnabled: true),
				new AspectFieldViewModel(AspectKind.Product, "-EnProdukt")
			},
			commandsFactory: new CommandsFactory(),
			validateChanges: _ => new Dictionary<AspectKind, string>(),
			saveChanges: _=> true
			)
		{

		}
	}
}
