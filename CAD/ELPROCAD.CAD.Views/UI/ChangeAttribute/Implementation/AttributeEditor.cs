using ELPROCAD.APP.Core.AppModel.Commands;
using ELPROCAD.APP.Core.AppModel.Validation;
using ELPROCAD.APP.Core.Readers.Model;
using ELPROCAD.CAD.Library.Analysis.Extraction;
using ELPROCAD.CAD.Library.DataType.Aspects;
using ELPROCAD.CAD.Views.Delegates;
using ELPROCAD.CAD.Views.UI.ChangeAttribute.View;
using ELPROCAD.CAD.Views.UI.ChangeAttribute.ViewModel;
using ELPROCAD.View.Resources.ViewModel.Aspects;
using System.Windows;

#if BRX_APP
using AcAp = Bricscad.ApplicationServices;
using AcDb = Teigha.DatabaseServices;
#endif

namespace ELPROCAD.CAD.Views.UI.ChangeAttribute.Implementation
{
	public static class AttributeEditor
	{
		public static bool Edit(
			AcDb.Database db, 
			AcDb.ObjectId anchorId, 
			ISet<string> visibleTags, 
			IObjectExtractor objectExtractor, 
			ExtractionProfile extractionProfile, 
			ICommandsFactory commandsFactory,			
			IReadOnlyList<IReadOnlyList<(string Tag, string? Value)>> enclosingWhiteboxes,
			SaveAttributeChanges? saveChanges = null,
			AspectDesignations? currentDesignations = null)
		{
			//var fields = ReadFields(db, anchorId);

			// ReadCurrentDesignations uses ReadFields when no current designations were supplied.
			var designations = currentDesignations ?? ReadCurrentDesignations(db, anchorId, objectExtractor, extractionProfile.Separator, Array.Empty<IReadOnlyList<(string tag, string? Value)>>());

			// Share the same field instances between the dialog and ApplyChanges.
			var fields = designations.Values
				.Select(entry => new AspectFieldViewModel(entry.Key, entry.Value, isEnabled: true))
				.ToArray();

			// Capture the original local CAD values by tag.
			var originalValues = ReadFields(db, anchorId).ToDictionary(
				entry => entry.Key,
				entry => entry.Value.Value,
				StringComparer.OrdinalIgnoreCase);

			bool ApplyChanges(IReadOnlyDictionary<AspectKind, string> changes)
			{
				var editedLocalValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				var hasErrors = false;

				foreach (var field in fields)
				{
					if (!changes.TryGetValue(field.Aspect, out var designation))
						continue;

					var candidates = FindLocalChanges(
						extractionProfile, field.Aspect, designation, originalValues, enclosingWhiteboxes);

					if (candidates.Count != 1)
					{
						field.ErrorMessage = candidates.Count == 0
							? "The designation cannot be applied by changing one local attribute."
							: "The designation matches more than one local attribute.";
						hasErrors = true;
						continue;
					}

					var candidate = candidates.Single();

					if (editedLocalValues.TryGetValue(candidate.Key, out var previousValue) &&
						!string.Equals(previousValue, candidate.Value, StringComparison.Ordinal))
					{
						field.ErrorMessage = "Another aspect requests a different value for the same attribute.";
						hasErrors = true;
						continue;
					}

					editedLocalValues[candidate.Key] = candidate.Value;
				}

				// Save only after every edited aspect resolves to a local attribute.
				// Registered symbols use the values read back from MDBX.
				// New anchors use the validated local values.
				var valuesToWrite = saveChanges == null
					? editedLocalValues
					: saveChanges(editedLocalValues);

				if (valuesToWrite == null)
					return false;

				var rawFields = ReadFields(db, anchorId);

				using var transaction = db.TransactionManager.StartTransaction();

				AcAp.Application.DocumentManager.MdiActiveDocument?.Editor.WriteMessage(
	saveChanges == null
		? "\nELP: Writing directly to CAD. No MDBX callback was supplied."
		: "\nELP: Writing to CAD after the MDBX callback returned values.");

				foreach (var value in valuesToWrite)
					WriteValue(transaction, rawFields[value.Key].Id, value.Value, visibleTags);

				transaction.Commit();
				return true;
			}

			// Use resolved designations when supplied, otherwise show the block's local attributes.
			var viewModel = new EditAttributeViewModel(
				fields, 
				commandsFactory, 
				validateChanges: changes => AttributeChangeValidator.Validate(extractionProfile, changes),
				saveChanges: ApplyChanges);			

			var dialog = new EditAttributeDialog(viewModel);

			if (AcAp.Application.ShowModalWindow(AcAp.Application.MainWindow.Handle, dialog, true) != true)
			{
				return false;
			}

			return true;
		}

		/// <summary>
		/// Reads the current aspect designations using the same extractor as sheet analysis.
		/// </summary>
		/// <summary>
		/// Reads the current designations using the same aspect extractor as sheet analysis.
		/// </summary>
		public static AspectDesignations ReadCurrentDesignations(AcDb.Database database, AcDb.ObjectId blockId,	IObjectExtractor extractor,	string separator, IReadOnlyList<IReadOnlyList<(string Tag, string? Value)>> whiteboxes)
		{
			var attributes = ReadFields(database, blockId)
				.Select(field => (Tag: field.Key, Value: (string?)field.Value.Value))
				.ToArray();

			var extraction = extractor.Extract(attributes, whiteboxes);

			if (!extraction.IsValid)
			{
				throw new InvalidOperationException(string.Join(
					Environment.NewLine,
					extraction.Errors.Select(error => error.Message)));
			}

			// Format all extracted aspects for display, including empty paths.
			var designations = extraction.Aspects.ToDictionary(
				aspect => aspect.Kind,
				aspect => string.Join(separator, aspect.Levels));

			return new AspectDesignations(designations);
		}


		internal static IReadOnlyDictionary<AspectKind, string> GetFieldChanges(IEnumerable<AspectFieldViewModel> fields)
		{
			return fields
				.Where(field => field.IsChanged)
				.ToDictionary(field => field.Aspect, field => field.Value);
		}

		private static Dictionary<string, (AcDb.ObjectId Id, string Value)> ReadFields(AcDb.Database db, AcDb.ObjectId anchorId)
		{
			var requiredTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "REF_DES_1", "REF_DES_2", "REF_DES_3" };

			var fields = new Dictionary<string, (AcDb.ObjectId Id, string Value)>(StringComparer.OrdinalIgnoreCase);

			using var tr = db.TransactionManager.StartOpenCloseTransaction();

			var anchor = (AcDb.BlockReference)tr.GetObject(anchorId, AcDb.OpenMode.ForRead);

			foreach(AcDb.ObjectId attId in anchor.AttributeCollection)
			{
				if (attId.IsErased)
					continue;

				if (tr.GetObject(attId, AcDb.OpenMode.ForRead) is not AcDb.AttributeReference attRef)
					continue;

				if(!requiredTags.Contains(attRef.Tag))
					continue;

				if (fields.ContainsKey(attRef.Tag))
					throw new InvalidOperationException($"The Whitebox anchor has duplicate attribute '{attRef.Tag}'.");

				fields.Add(attRef.Tag, (attId, attRef.TextString));
			}

			foreach(var tag  in requiredTags)
				if(!fields.ContainsKey(tag))
					throw new InvalidOperationException($"The box anchor is missing attribute '{tag}'.");

			return fields;
		}

		private static void WriteValue(AcDb.Transaction tr, AcDb.ObjectId id, string value, ISet<string> visibleTags)
		{
			var attribute = (AcDb.AttributeReference)tr.GetObject(id, AcDb.OpenMode.ForWrite);

			attribute.TextString = value;
			attribute.Invisible =
				!visibleTags.Contains(attribute.Tag) ||
				string.IsNullOrWhiteSpace(value);
		}

		private static IReadOnlyDictionary<string, string> FindLocalChanges(ExtractionProfile profile, AspectKind aspect, string designation, IReadOnlyDictionary<string, string> originalValues, IReadOnlyList<IReadOnlyList<(string Tag, string? Value)>> enclosingWhiteboxes)
		{
			var candidates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

			var rule = profile.AspectRules.SingleOrDefault(rule =>
				string.Equals(rule.Aspect, aspect.ToString(), StringComparison.OrdinalIgnoreCase));

			if (rule == null)
				return candidates;

			var sources = new List<(string? LocalTag, string[] Values)>();

			foreach (var source in rule.Sources)
			{
				var tag = profile.AttributeMappings[source.Role];

				switch (source.Scope)
				{
					case ExtractionSourceScope.Symbol:
						if (originalValues.TryGetValue(tag, out var rawValue))
						{
							sources.Add((tag, string.IsNullOrWhiteSpace(rawValue)
								? Array.Empty<string>()
								: new[] { rawValue.Trim() }));
						}
						break;

					case ExtractionSourceScope.EnclosingWhiteboxes:
						var inheritedValues = enclosingWhiteboxes
							.SelectMany(box => box)
							.Where(attribute => string.Equals(attribute.Tag, tag, StringComparison.OrdinalIgnoreCase))
							.Select(attribute => attribute.Value?.Trim())
							.OfType<string>()
							.Where(value => value.Length > 0)
							.ToArray();

						sources.Add((null, inheritedValues));
						break;
				}
			}

			var separator = profile.Separator;

			for (var index = 0; index < sources.Count; index++)
			{
				var tag = sources[index].LocalTag;
				if (tag == null)
					continue;

				var before = sources.Take(index).SelectMany(source => source.Values).ToArray();
				var after = sources.Skip(index + 1).SelectMany(source => source.Values).ToArray();

				// An empty local value contributes no level or separator.
				var withoutLocalValue = string.Join(separator, before.Concat(after));
				if (string.Equals(designation, withoutLocalValue, StringComparison.Ordinal))
				{
					if (!string.IsNullOrWhiteSpace(originalValues[tag]))
						candidates.Add(tag, string.Empty);

					continue;
				}

				var prefix = before.Length == 0 ? string.Empty : string.Join(separator, before) + separator;
				var suffix = after.Length == 0 ? string.Empty : separator + string.Join(separator, after);

				if (designation.Length <= prefix.Length + suffix.Length ||
					!designation.StartsWith(prefix, StringComparison.Ordinal) ||
					!designation.EndsWith(suffix, StringComparison.Ordinal))
				{
					continue;
				}

				// Preserve separators within the local value.
				var localValue = designation.Substring(
					prefix.Length, designation.Length - prefix.Length - suffix.Length);

				if (!string.IsNullOrWhiteSpace(localValue) &&
					!string.Equals(originalValues[tag].Trim(), localValue, StringComparison.Ordinal))
				{
					candidates.Add(tag, localValue);
				}
			}
			return candidates;
		}
	}
}
