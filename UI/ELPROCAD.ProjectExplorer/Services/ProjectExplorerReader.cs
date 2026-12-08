using ELPROCAD.DataAccess.Contracts.MDBX.Aspects;
using ELPROCAD.DataAccess.Contracts.MDBX.Objects;
using ELPROCAD.DataAccess.Repositories.MDBX;
using ELPROCAD.ProjectExplorer.UIs.ProjectExplorerWindow.ViewModel;
using System.Globalization;
using ELPROCAD.DataAccess.Contracts.PDSX.Fields;
using ELPROCAD.DataAccess.Repositories.PDSX;

namespace ELPROCAD.ProjectExplorer.Services
{
	/// <summary>
	/// Reads project navigation and grid rows without retaining a database session.
	/// </summary>
	internal sealed class ProjectExplorerReader
	{
		private readonly IMdbxRepository _mdbx;
		private readonly Guid _projectId;

		private readonly IReadOnlyList<string> _activeAspects;

		private readonly IReadOnlyList<IObjectFieldDefinition> _fieldDefinitions;

		private readonly Dictionary<string, (Func<IEnumerable<IAspectNode>> ReadNodes, Func<IEngineeringObject, Guid?> GetNodeId)> _aspectReaders;

		public ProjectExplorerReader(IMdbxRepository mdbx, Guid projectId, IReadOnlyList<string> activeAspects, IReadOnlyList<IObjectFieldDefinition> fieldDefinitions)
		{
			_mdbx = mdbx ?? throw new ArgumentNullException(nameof(mdbx));
			if (projectId == Guid.Empty)
				throw new ArgumentException("A project identifier is required.", nameof(projectId));

			_fieldDefinitions = fieldDefinitions ?? throw new ArgumentNullException(nameof(fieldDefinitions));

			_projectId = projectId;

			_aspectReaders = new(StringComparer.OrdinalIgnoreCase)
			{
				["Location"] = (
				() => _mdbx.Location.GetByProjectId(_projectId),
				entity => entity.LocationId),

				["Function"] = (
				() => _mdbx.Function.GetByProjectId(_projectId),
				entity => entity.FunctionId)
			};

			_activeAspects = activeAspects
				.Where(_aspectReaders.ContainsKey)
				.Distinct(StringComparer.OrdinalIgnoreCase)
				.ToArray();
		}

		/// <summary>
		/// Creates a view model populated from the selected project's database.
		/// Must be called on the window's UI thread.
		/// </summary>
		public ProjectExplorerViewModel CreateViewModel()
		{
			var model = new ProjectExplorerViewModel(ReadRows)
			{
				ActiveAspects = _activeAspects,
				
				ObjectFieldColumns = _fieldDefinitions
				.Select(field => (
				Key: field.Id.ToString("N"),
				Header: field.DisplayName,
				IsDecimal: field.DataType == ObjectFieldDataType.Decimal))
				.ToArray()
			};

			foreach (var node in ReadNodes())
				model.Nodes.Add(node);

			model.SelectedNode = model.Nodes[0];

			return model;
		}

		/// <summary>
		/// Builds the location hierarchy and the document/sheet hierarchy.
		/// </summary>
		public IReadOnlyList<ProjectTreeNodeViewModel> ReadNodes()
		{
			var locationRoot = new ProjectTreeNodeViewModel(ProjectTreeNodeKind.Locations, "Locations")
			{
				IsExpanded = true
			};

			var functionRoot = new ProjectTreeNodeViewModel(ProjectTreeNodeKind.Functions, "Functions")
			{
				IsExpanded = true
			};

			var documentRoot = new ProjectTreeNodeViewModel(ProjectTreeNodeKind.Documents, "Documents")
			{
				IsExpanded = true
			};

			#region Location

			var locations = _mdbx.Location.GetByProjectId(_projectId);

			var locationChildren = locations.Where(x => x.ParentId.HasValue)
				.ToLookup(x => x.ParentId!.Value);

			var visitedLocation = new HashSet<Guid>();

			ProjectTreeNodeViewModel CreateLocationNode(ILocation location)
			{
				if (!visitedLocation.Add(location.Id))
					throw new InvalidOperationException("The location hierarchy contains a cycle or duplicate identifier.");

				var node = new ProjectTreeNodeViewModel(
					ProjectTreeNodeKind.Location, location.Designation, location.Id);

				foreach (var child in locationChildren[location.Id]
					.OrderBy(x => x.Designation, StringComparer.OrdinalIgnoreCase))
				{
					node.Children.Add(CreateLocationNode(child));
				}

				return node;
			}

			foreach (var location in locations.Where(x => !x.ParentId.HasValue)
			   .OrderBy(x => x.Designation, StringComparer.OrdinalIgnoreCase))
			{
				locationRoot.Children.Add(CreateLocationNode(location));
			}

			if (visitedLocation.Count != locations.Count)
				throw new InvalidOperationException("Some locations cannot be reached from a root. Check for missing parents or cycles.");

			#endregion Location

			#region Function

			var functions = _mdbx.Function.GetByProjectId(_projectId);

			var functionChildren = functions.Where(x => x.ParentId.HasValue)
				.ToLookup(x => x.ParentId!.Value);

			var visitedFunction = new HashSet<Guid>();

			ProjectTreeNodeViewModel CreateFunctionNode(IFunction function)
			{
				if (!visitedFunction.Add(function.Id))
					throw new InvalidOperationException("The function hierarchy contains a cycle or duplicate identifier.");

				var node = new ProjectTreeNodeViewModel(ProjectTreeNodeKind.Function, function.Designation, function.Id);

				foreach (var child in functionChildren[function.Id].OrderBy(x => x.Designation, StringComparer.OrdinalIgnoreCase))
					node.Children.Add(CreateFunctionNode(child));

				return node;
			}

			foreach (var function in functions.Where(x => !x.ParentId.HasValue).OrderBy(x => x.Designation, StringComparer.OrdinalIgnoreCase))
				functionRoot.Children.Add(CreateFunctionNode(function));

			if (visitedFunction.Count != functions.Count)
				throw new InvalidOperationException("Some functions cannot be reached from a root. Check for missing parents or cycles.");

			#endregion Function

			#region Documents 

			foreach (var document in _mdbx.Document.GetAll()
				.Where(x => x.ProjectId == _projectId)
				.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
			{
				var documentNode = new ProjectTreeNodeViewModel(
					ProjectTreeNodeKind.Document, document.Name, document.Id);

				foreach (var sheet in _mdbx.Sheet.GetByDocumentId(document.Id)
					.OrderBy(x => x.SheetNo, StringComparer.OrdinalIgnoreCase))
				{
					documentNode.Children.Add(new ProjectTreeNodeViewModel(
						ProjectTreeNodeKind.Sheet, sheet.SheetNo, sheet.Id));
				}

				documentRoot.Children.Add(documentNode);
			}

			#endregion Documents

			return new[] { locationRoot, functionRoot, documentRoot };
		}

		/// <summary>
		/// Reads rows for the selected node. Grid sorting remains a view responsibility.
		/// </summary>
		public IEnumerable<ProjectExplorerRow> ReadRows(ProjectTreeNodeViewModel node)
		{
			if (node == null)
				throw new ArgumentNullException(nameof(node));

			switch (node.Kind)
			{
				case ProjectTreeNodeKind.Locations:
					return ReadObjectRows(_mdbx.EngineeringObject.GetByProjectId(_projectId)
						.Where(x => x.LocationId.HasValue));

				//case ProjectTreeNodeKind.Location:
				//	// Only direct members are shown, not members of descendant nodes.
				//	return ReadObjectRows(_mdbx.EngineeringObject.GetByLocationId(node.EntityId!.Value));
				case ProjectTreeNodeKind.Location:
					return ReadLocationSubtree(node.EntityId!.Value);

				case ProjectTreeNodeKind.Functions:
					return ReadObjectRows(_mdbx.EngineeringObject.GetByProjectId(_projectId)
						.Where(x => x.FunctionId.HasValue));

				case ProjectTreeNodeKind.Function:
					return ReadFunctionSubtree(node.EntityId!.Value);

				case ProjectTreeNodeKind.Documents:
					return _mdbx.Document.GetAll()
						.Where(x => x.ProjectId == _projectId)
						.Select(x => new ProjectExplorerRow(x.Id, x.Name, x.Path))
						.ToArray();

				case ProjectTreeNodeKind.Document:
					return ReadObjectRows(_mdbx.EngineeringObject.GetBySheetId(node.EntityId!.Value), node.EntityId.Value);

				case ProjectTreeNodeKind.Sheet:
					// The repository resolves sheet membership through CAD symbol links.
					return ReadObjectRows(_mdbx.EngineeringObject.GetBySheetId(node.EntityId!.Value));

				default:
					throw new ArgumentOutOfRangeException(nameof(node), "The node kind is not supported.");
			}
		}

		private IReadOnlyList<ProjectExplorerRow> ReadObjectRows(IEnumerable<IEngineeringObject> objects, Guid? sheetId = null)
		{
			var nodesByAspect = _activeAspects.ToDictionary(
				aspect => aspect,
				aspect => _aspectReaders[aspect].ReadNodes().ToDictionary(node => node.Id),
				StringComparer.OrdinalIgnoreCase);

			string ReadAspectPath(Guid id, IReadOnlyDictionary<Guid, IAspectNode> nodes)
			{
				var parts = new List<string>();
				var visited = new HashSet<Guid>();
				Guid? currentId = id;

				while (currentId.HasValue)
				{
					if (!visited.Add(currentId.Value))
						throw new InvalidOperationException("The aspect hierarchy contains a cycle.");

					if (!nodes.TryGetValue(currentId.Value, out var node))
						throw new InvalidOperationException($"Aspect '{currentId.Value}' was not found in the project.");

					parts.Add(node.Designation);
					currentId = node.ParentId;
				}

				parts.Reverse();
				// TODO: Apply configured designation formatting instead of a fixed separator.
				return string.Join(".", parts);
			}

			var entities = objects
				.Where(entity => entity.ProjectId == _projectId)
				.GroupBy(entity => entity.Id)
				.Select(group => group.First())
				.ToArray();

			var definitionsById = _fieldDefinitions.ToDictionary(field => field.Id);

			var valuesByObject = _mdbx.EngineeringObjectFieldValue
				.GetByObjectIds(entities.Select(entity => entity.Id))
				.Where(value => definitionsById.ContainsKey(value.FieldDefinitionId))
				.ToLookup(value => value.EngineeringObjectId);

			return entities.Select(entity =>
				{
					var aspectValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

					foreach (var aspect in _activeAspects)
					{
						var nodeId = _aspectReaders[aspect].GetNodeId(entity);
						aspectValues.Add(aspect, nodeId.HasValue
							? ReadAspectPath(nodeId.Value, nodesByAspect[aspect])
							: string.Empty);
					}

					var title = _activeAspects.Select(aspect => aspectValues[aspect])
						.FirstOrDefault(value => value.Length > 0) ?? entity.Id.ToString();

					return new ProjectExplorerRow(
						entity.Id,
						title,
						readSymbols: () => ReadSymbols(entity.Id, sheetId))
					{
						AspectValues = aspectValues,
						Status = entity.IsMarkedForDeletion ? "Marked for deletion" : string.Empty,
						ObjectFieldValues = valuesByObject[entity.Id].ToDictionary(
							value => value.FieldDefinitionId.ToString("N"),
							value => FormatObjectFieldValue(definitionsById[value.FieldDefinitionId], value.Value))
					};
				})
				.ToArray();
		}

		/// <summary>
		/// Reads objects assigned to the selected location or any descendant.
		/// </summary>
		private IReadOnlyList<ProjectExplorerRow> ReadLocationSubtree(Guid locationId)
		{
			var locations = _mdbx.Location.GetByProjectId(_projectId);

			var children = locations
				.Where(location => location.ParentId.HasValue)
				.ToLookup(location => location.ParentId!.Value);

			var locationIds = new HashSet<Guid>();
			var pending = new Stack<Guid>();
			pending.Push(locationId);

			while (pending.Count > 0)
			{
				var currentId = pending.Pop();

				if (!locationIds.Add(currentId))
				{
					throw new InvalidOperationException(
						"The location hierarchy contains a cycle or duplicate identifier.");
				}

				foreach (var child in children[currentId])
					pending.Push(child.Id);
			}

			var objects = _mdbx.EngineeringObject
				.GetByProjectId(_projectId)
				.Where(entity =>
					entity.LocationId.HasValue &&
					locationIds.Contains(entity.LocationId.Value));

			return ReadObjectRows(objects);
		}

		/// <summary>
		/// Reads objects assigned to the selected function or any descendant.
		/// </summary>
		private IReadOnlyList<ProjectExplorerRow> ReadFunctionSubtree(Guid functionId)
		{
			var functions = _mdbx.Function.GetByProjectId(_projectId);

			var children = functions
				.Where(function => function.ParentId.HasValue)
				.ToLookup(function => function.ParentId!.Value);

			var functionIds = new HashSet<Guid>();
			var pending = new Stack<Guid>();
			pending.Push(functionId);

			while (pending.Count > 0)
			{
				var currentId = pending.Pop();

				if (!functionIds.Add(currentId))
					throw new InvalidOperationException("The function hierarchy contains a cycle or duplicate identifier.");

				foreach (var child in children[currentId])
					pending.Push(child.Id);
			}

			var objects = _mdbx.EngineeringObject
				.GetByProjectId(_projectId)
				.Where(entity =>
					entity.FunctionId.HasValue &&
					functionIds.Contains(entity.FunctionId.Value));

			return ReadObjectRows(objects);
		}

		private IReadOnlyList<ProjectExplorerSymbol> ReadSymbols(Guid objectId, Guid? sheetId)
		{
			var documents = _mdbx.Document.GetAll()
				.Where(x => x.ProjectId == _projectId)
				.ToDictionary(x => x.Id);

			return _mdbx.CadSymbolLink.GetByObjectId(objectId)
				.Where(x =>
					!x.IsDetached &&
					(!sheetId.HasValue || x.SheetId == sheetId.Value))
				.Select(link =>
				{
					if (!documents.TryGetValue(link.DocumentId, out var document))
					{
						throw new InvalidOperationException(
							"The symbol document is missing from this project.");
					}

					var sheet = _mdbx.Sheet.GetById(link.SheetId);

					if (sheet == null || sheet.DocumentId != document.Id)
					{
						throw new InvalidOperationException(
							"The symbol sheet does not belong to its document.");
					}

					return new ProjectExplorerSymbol(
						link.Id,
						$"{document.Name} \\ {sheet.SheetNo} — {link.BlockHandle:X}",
						() => ReadSymbolDetails(objectId, link.Id));
				})
				.ToArray();
		}

		private (IReadOnlyList<string> Terminals, IReadOnlyList<string> References) ReadSymbolDetails(Guid objectId, Guid linkId)
		{
			var link = _mdbx.CadSymbolLink.GetByObjectId(objectId)
				.SingleOrDefault(x => x.Id == linkId && !x.IsDetached)
				?? throw new InvalidOperationException(
					"The symbol is no longer active. Reopen the details.");

			var reference = _mdbx.CadSymbolLink.GetReferenceContact(link.Id);
			string[] terminals;

			if (reference != null)
			{
				terminals = _mdbx.CadSymbolLink.GetReferenceTerminals(link.Id)
					.Select(x =>
						$"{x.Tag}: {(string.IsNullOrWhiteSpace(x.Value) ? "(empty)" : x.Value)}")
					.ToArray();
			}
			else
			{
				var catalog = _mdbx.CadSymbolLink.GetObjectTerminals(objectId)
					.ToDictionary(x => x.Id);

				terminals = _mdbx.CadSymbolLink.GetTerminals(link.Id)
					.Select(slot =>
					{
						if (!catalog.TryGetValue(
							slot.EngineeringObjectTerminalId,
							out var terminal))
						{
							throw new InvalidOperationException(
								"A symbol terminal is missing from the object catalog.");
						}

						return $"{slot.Tag}: {terminal.Designation}";
					})
					.ToArray();
			}

			// Show explicit document names independently of CAD XREF formatting.
			var references = _mdbx.CadSymbolLink.GetReferenceTargets(link.Id)
				.Select(x =>
					$"{x.DocumentName}\\{x.SheetNo}" +
					(x.Column != null && x.Row != null
						? $" ({x.Column}.{x.Row})"
						: ""))
				.Distinct(StringComparer.Ordinal)
				.ToArray();

			return (terminals, references);
		}

		private static ProjectExplorerFieldValue FormatObjectFieldValue(IObjectFieldDefinition definition, string value)
		{
			const NumberStyles styles = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;

			if (definition.DataType == ObjectFieldDataType.Decimal &&
				decimal.TryParse(value, styles, CultureInfo.InvariantCulture, out var number))
			{
				return new ProjectExplorerFieldValue(
					number.ToString(CultureInfo.CurrentCulture),
					number);
			}

			return new ProjectExplorerFieldValue(value);
		}
	}
}
