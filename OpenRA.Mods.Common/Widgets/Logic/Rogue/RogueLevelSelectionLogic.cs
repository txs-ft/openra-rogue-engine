#region Copyright & License Information
/*
 * Copyright (c) The OpenRA Developers and Contributors
 * This file is part of OpenRA, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */
#endregion

using System;
using System.IO;
using System.Linq;
using OpenRA.Widgets;

namespace OpenRA.Mods.Common.Widgets.Logic
{
	/// <summary>
	/// Ordered mission list for the project's own single-player game. Missions are started through
	/// <see cref="Game.StartLocalMission"/> with the in-page connection; the stock mission browser
	/// (which starts a local server and lists the original campaigns) is not used.
	/// </summary>
	public class RogueLevelSelectionLogic : ChromeLogic
	{
		sealed class MissionDefinition
		{
			public readonly string MapId;
			public readonly string Title;
			public readonly string Description;

			public MissionDefinition(string mapId, string title, string description)
			{
				MapId = mapId;
				Title = title;
				Description = description;
			}
		}

		// Order here is the order shown in the level selection screen. The RMBO prototype is first.
		static readonly MissionDefinition[] Missions =
		[
			new("rmbo", "RMBO Click Move Prototype",
				"Select the commando and right-click to move. This mission verifies the in-page mission lifecycle.")
		];

		readonly ModData modData;
		readonly Action onExit;
		readonly ScrollPanelWidget missionList;
		readonly ScrollItemWidget missionTemplate;
		readonly LabelWidget missionTitle;
		readonly LabelWidget missionDescription;
		readonly LabelWidget missionStatus;
		readonly MapPreviewWidget missionPreview;
		readonly ButtonWidget startButton;

		MissionDefinition selectedMission;
		MapPreview selectedPreview;

		[ObjectCreator.UseCtor]
		public RogueLevelSelectionLogic(Widget widget, ModData modData, Action onExit)
		{
			this.modData = modData;
			this.onExit = onExit;

			missionList = widget.Get<ScrollPanelWidget>("MISSION_LIST");
			missionTemplate = widget.Get<ScrollItemWidget>("MISSION_TEMPLATE");
			missionTitle = widget.Get<LabelWidget>("MISSION_TITLE");
			missionDescription = widget.Get<LabelWidget>("MISSION_DESCRIPTION");
			missionStatus = widget.Get<LabelWidget>("MISSION_STATUS");
			missionPreview = widget.Get<MapPreviewWidget>("MISSION_PREVIEW");
			startButton = widget.Get<ButtonWidget>("START_BUTTON");

			missionPreview.Preview = () => selectedPreview;
			missionTitle.GetText = () => selectedPreview?.Title ?? selectedMission?.Title ?? "";
			missionDescription.GetText = () => selectedMission?.Description ?? "";
			missionStatus.GetText = () => selectedPreview == null ? "Loading mission map..." : "";

			missionList.RemoveChildren();
			foreach (var mission in Missions)
			{
				var captured = mission;
				var item = ScrollItemWidget.Setup(missionTemplate,
					() => selectedMission == captured,
					() => SelectMission(captured));
				item.Get<LabelWidget>("TITLE").GetText = () => captured.Title;
				missionList.AddChild(item);
			}

			SelectMission(Missions[0]);

			startButton.IsDisabled = () => selectedPreview == null || selectedPreview.Status != MapStatus.Available;
			startButton.OnClick = () =>
			{
				if (selectedPreview != null && selectedPreview.Status == MapStatus.Available)
					Game.StartLocalMission(selectedPreview.Uid);
			};

			widget.Get<ButtonWidget>("BACK_BUTTON").OnClick = () =>
			{
				Ui.CloseWindow();
				onExit?.Invoke();
			};
		}

		void SelectMission(MissionDefinition mission)
		{
			selectedMission = mission;
			selectedPreview = FindPreview(mission);
		}

		MapPreview FindPreview(MissionDefinition mission)
		{
			if (mission == null)
				return null;

			var mapName = Path.GetFileName(mission.MapId.TrimEnd('/', '\\'));
			return modData.MapCache.FirstOrDefault(m =>
				m.Status == MapStatus.Available &&
				(m.Uid == mission.MapId ||
					string.Equals(Path.GetFileName(m.Path.TrimEnd('/', '\\')), mapName, StringComparison.OrdinalIgnoreCase)));
		}

		public override void Tick()
		{
			// Bundled maps are loaded in the background after the home menu appears. Keep looking
			// until the selected mission's map is available, then leave the preview alone.
			if (selectedPreview == null)
				selectedPreview = FindPreview(selectedMission);
		}
	}
}
