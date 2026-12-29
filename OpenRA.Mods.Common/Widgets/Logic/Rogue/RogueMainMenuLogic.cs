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

using OpenRA.Widgets;

namespace OpenRA.Mods.Common.Widgets.Logic
{
	/// <summary>
	/// The project home menu shown over the blank shellmap. It offers only the two entries the
	/// single-player game needs; the stock OpenRA main menu (news, account links, quit) is not used.
	/// </summary>
	public class RogueMainMenuLogic : ChromeLogic
	{
		[ObjectCreator.UseCtor]
		public RogueMainMenuLogic(Widget widget, ModData modData)
		{
			var menu = widget.Get("MENU");
			var panelOpen = false;

			// The level panel is drawn in its own window, so hide the home buttons while it is open.
			// The home widget itself must stay attached so that closing the panel brings it back.
			widget.IsVisible = () => !panelOpen;
			menu.Get<ButtonWidget>("LEVEL_SELECTION_BUTTON").OnClick = () =>
			{
				panelOpen = true;
				Game.OpenWindow("ROGUE_LEVEL_SELECTION", new WidgetArgs
				{
					{ "onExit", () => panelOpen = false }
				});
			};

			// Saving is not implemented yet. Keep the button in place for the agreed home layout,
			// but do not pretend to load anything.
			menu.Get<ButtonWidget>("LOAD_GAME_BUTTON").IsDisabled = () => true;
		}
	}
}
