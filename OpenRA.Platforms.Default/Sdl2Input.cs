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
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using SDL2;

namespace OpenRA.Platforms.Default
{
	sealed class Sdl2Input
	{
		MouseButton lastButtonBits = MouseButton.None;
		readonly Dictionary<long, Vector2> touchFingers = [];
		bool touchMultiTouchUsed;
		bool touchMouseDown;
		long touchPrimaryFinger;
		int2 touchDownPosition;
		int2 touchLastPosition;
		float touchPinchDistance = -1f;
		bool touchPinchMoved;

		public static string GetClipboardText() { return SDL.SDL_GetClipboardText(); }
		public static bool SetClipboardText(string text) { return SDL.SDL_SetClipboardText(text) == 0; }

		static MouseButton MakeButton(byte b)
		{
			return b == SDL.SDL_BUTTON_LEFT ? MouseButton.Left
				: b == SDL.SDL_BUTTON_RIGHT ? MouseButton.Right
				: b == SDL.SDL_BUTTON_MIDDLE ? MouseButton.Middle
				: 0;
		}

		static Modifiers MakeModifiers(int raw)
		{
			return ((raw & (int)SDL.SDL_Keymod.KMOD_ALT) != 0 ? Modifiers.Alt : 0)
				 | ((raw & (int)SDL.SDL_Keymod.KMOD_CTRL) != 0 ? Modifiers.Ctrl : 0)
				 | ((raw & (int)SDL.SDL_Keymod.KMOD_LGUI) != 0 ? Modifiers.Meta : 0)
				 | ((raw & (int)SDL.SDL_Keymod.KMOD_RGUI) != 0 ? Modifiers.Meta : 0)
				 | ((raw & (int)SDL.SDL_Keymod.KMOD_SHIFT) != 0 ? Modifiers.Shift : 0);
		}

		static int2 EventPosition(Sdl2PlatformWindow device, int x, int y)
		{
			// On Windows and Linux (X11) events are given in surface coordinates
			// These must be scaled to our effective window coordinates
			// Round fractional components up to avoid rounding small deltas to 0
			if (Platform.CurrentPlatform != PlatformType.OSX && device.EffectiveWindowSize != device.SurfaceSize)
			{
				var s = 1 / device.EffectiveWindowScale;
				return new int2((int)(Math.Sign(x) / 2f + x * s), (int)(Math.Sign(x) / 2f + y * s));
			}

			// On macOS we must still account for the user-requested scale modifier
			if (Platform.CurrentPlatform == PlatformType.OSX && device.EffectiveWindowScale != device.NativeWindowScale)
			{
				var s = device.NativeWindowScale / device.EffectiveWindowScale;
				return new int2((int)(Math.Sign(x) / 2f + x * s), (int)(Math.Sign(x) / 2f + y * s));
			}

			return new int2(x, y);
		}

		static bool BrowserTouchInput => OperatingSystem.IsBrowser();

		static int2 TouchPosition(Sdl2PlatformWindow device, SDL.SDL_TouchFingerEvent finger)
		{
			var size = device.NativeWindowSize;
			return EventPosition(device,
				(int)MathF.Round(finger.x * size.Width),
				(int)MathF.Round(finger.y * size.Height));
		}

		float TouchPinchDistance()
		{
			using var e = touchFingers.Values.GetEnumerator();
			if (!e.MoveNext())
				return 0f;

			var first = e.Current;
			if (!e.MoveNext())
				return 0f;

			return Vector2.Distance(first, e.Current);
		}

		Vector2 TouchMidpoint()
		{
			var total = Vector2.Zero;
			foreach (var finger in touchFingers.Values)
				total += finger;

			return total / touchFingers.Count;
		}

		static void SendTouchTap(IInputHandler inputHandler, int2 position, Modifiers mods)
		{
			inputHandler.OnMouseInput(new MouseInput(MouseInputEvent.Move, MouseButton.None, position, int2.Zero, mods, 0));
			var tapCount = MultiTapDetection.DetectFromMouse((byte)SDL.SDL_BUTTON_LEFT, position);
			inputHandler.OnMouseInput(new MouseInput(MouseInputEvent.Down, MouseButton.Left, position, int2.Zero, mods, tapCount));
			inputHandler.OnMouseInput(new MouseInput(MouseInputEvent.Up, MouseButton.Left, position, int2.Zero, mods, MultiTapDetection.InfoFromMouse((byte)SDL.SDL_BUTTON_LEFT)));
		}

		void CancelTouchMouse(IInputHandler inputHandler)
		{
			if (!touchMouseDown)
				return;

			inputHandler.OnMouseCancel();
			touchMouseDown = false;
		}

		void ResetTouchGesture(IInputHandler inputHandler)
		{
			CancelTouchMouse(inputHandler);
			touchFingers.Clear();
			touchMultiTouchUsed = false;
			touchPinchDistance = -1f;
			touchPinchMoved = false;
		}

		void OnFingerDown(Sdl2PlatformWindow device, IInputHandler inputHandler, SDL.SDL_TouchFingerEvent finger, Modifiers mods)
		{
			var position = TouchPosition(device, finger);
			touchFingers[finger.fingerId] = position.ToVector2();
			if (touchFingers.Count == 1)
			{
				touchPrimaryFinger = finger.fingerId;
				touchMultiTouchUsed = false;
				touchMouseDown = false;
				touchDownPosition = position;
				touchLastPosition = position;
				touchPinchDistance = -1f;
				touchPinchMoved = false;
				inputHandler.OnMouseInput(new MouseInput(MouseInputEvent.Move, MouseButton.None, position, int2.Zero, mods, 0));
				return;
			}

			touchMultiTouchUsed = true;
			CancelTouchMouse(inputHandler);
			touchPinchDistance = touchFingers.Count == 2 ? TouchPinchDistance() : -1f;
			touchPinchMoved = false;
		}

		void OnFingerMotion(Sdl2PlatformWindow device, IInputHandler inputHandler, SDL.SDL_TouchFingerEvent finger, Modifiers mods)
		{
			if (!touchFingers.ContainsKey(finger.fingerId))
				return;

			var position = TouchPosition(device, finger);
			touchFingers[finger.fingerId] = position.ToVector2();
			if (touchFingers.Count >= 2)
			{
				touchMultiTouchUsed = true;
				CancelTouchMouse(inputHandler);
				if (touchFingers.Count == 2)
					touchPinchMoved = true;
				else
				{
					touchPinchDistance = -1f;
					touchPinchMoved = false;
				}

				return;
			}

			if (finger.fingerId != touchPrimaryFinger || touchMultiTouchUsed)
				return;

			if (!touchMouseDown)
			{
				if ((position - touchDownPosition).Length > 10f)
				{
					touchMouseDown = true;
					touchLastPosition = touchDownPosition;
					inputHandler.OnMouseInput(new MouseInput(MouseInputEvent.Down, MouseButton.Left, touchDownPosition, int2.Zero, mods,
						MultiTapDetection.DetectFromMouse((byte)SDL.SDL_BUTTON_LEFT, touchDownPosition)));
				}
				else
				{
					inputHandler.OnMouseInput(new MouseInput(MouseInputEvent.Move, MouseButton.None, position, int2.Zero, mods, 0));
					return;
				}
			}

			var delta = position - touchLastPosition;
			touchLastPosition = position;
			inputHandler.OnMouseInput(new MouseInput(MouseInputEvent.Move, MouseButton.Left, position, delta, mods, 0));
		}

		void OnFingerUp(Sdl2PlatformWindow device, IInputHandler inputHandler, SDL.SDL_TouchFingerEvent finger, Modifiers mods)
		{
			if (!touchFingers.Remove(finger.fingerId))
				return;

			var position = TouchPosition(device, finger);
			if (touchFingers.Count > 0)
			{
				touchPinchDistance = -1f;
				touchPinchMoved = false;
				CancelTouchMouse(inputHandler);
				return;
			}

			if (!touchMultiTouchUsed)
			{
				if (touchMouseDown)
				{
					if (position != touchLastPosition)
					{
						var delta = position - touchLastPosition;
						touchLastPosition = position;
						inputHandler.OnMouseInput(new MouseInput(MouseInputEvent.Move, MouseButton.Left, position, delta, mods, 0));
					}

					inputHandler.OnMouseInput(new MouseInput(MouseInputEvent.Up, MouseButton.Left, position, int2.Zero, mods,
						MultiTapDetection.InfoFromMouse((byte)SDL.SDL_BUTTON_LEFT)));
					touchMouseDown = false;
				}
				else
					SendTouchTap(inputHandler, position, mods);
			}
			else
				CancelTouchMouse(inputHandler);

			touchMultiTouchUsed = false;
			touchPinchDistance = -1f;
			touchPinchMoved = false;
		}

		void ApplyTouchPinch()
		{
			if (!touchPinchMoved || touchFingers.Count != 2)
				return;

			var distance = TouchPinchDistance();
			if (touchPinchDistance > 0f && distance > 0f)
			{
				var scale = distance / touchPinchDistance;
				if (MathF.Abs(scale - 1f) > 0.001f)
				{
					var renderer = Game.BrowserGetWorldRenderer();
					if (renderer != null)
						renderer.Viewport.AdjustZoom(MathF.Log(scale), int2.FromVector(TouchMidpoint()));
				}
			}

			touchPinchDistance = distance;
			touchPinchMoved = false;
		}

		public void PumpInput(Sdl2PlatformWindow device, IInputHandler inputHandler, int2? lockedMousePosition)
		{
			var mods = MakeModifiers((int)SDL.SDL_GetModState());
			inputHandler.ModifierKeys(mods);
			MouseInput? pendingMotion = null;

			while (SDL.SDL_PollEvent(out var e) != 0)
			{
				switch (e.type)
				{
					case SDL.SDL_EventType.SDL_QUIT:
						// On macOS, we'd like to restrict Cmd + Q from suddenly exiting the game.
						if (Platform.CurrentPlatform != PlatformType.OSX || !mods.HasModifier(Modifiers.Meta))
							Game.Exit();

						break;

					case SDL.SDL_EventType.SDL_WINDOWEVENT:
					{
						switch (e.window.windowEvent)
						{
							case SDL.SDL_WindowEventID.SDL_WINDOWEVENT_FOCUS_LOST:
								device.HasInputFocus = false;
								if (BrowserTouchInput)
									ResetTouchGesture(inputHandler);
								break;

							case SDL.SDL_WindowEventID.SDL_WINDOWEVENT_FOCUS_GAINED:
								device.HasInputFocus = true;
								break;

							// Triggered when moving between displays with different DPI settings
							case SDL.SDL_WindowEventID.SDL_WINDOWEVENT_SIZE_CHANGED:
								device.WindowSizeChanged();
								break;

							case SDL.SDL_WindowEventID.SDL_WINDOWEVENT_HIDDEN:
							case SDL.SDL_WindowEventID.SDL_WINDOWEVENT_MINIMIZED:
								device.IsSuspended = true;
								break;

							case SDL.SDL_WindowEventID.SDL_WINDOWEVENT_EXPOSED:
							case SDL.SDL_WindowEventID.SDL_WINDOWEVENT_SHOWN:
							case SDL.SDL_WindowEventID.SDL_WINDOWEVENT_MAXIMIZED:
							case SDL.SDL_WindowEventID.SDL_WINDOWEVENT_RESTORED:
								device.IsSuspended = false;
								break;
						}

						break;
					}

					case SDL.SDL_EventType.SDL_MOUSEBUTTONDOWN:
					case SDL.SDL_EventType.SDL_MOUSEBUTTONUP:
					{
						// Mouse 1, Mouse 2 and Mouse 3 are handled as mouse inputs
						// Mouse 4 and Mouse 5 are treated as (pseudo) keyboard inputs
						if (e.button.button == SDL.SDL_BUTTON_LEFT ||
							e.button.button == SDL.SDL_BUTTON_MIDDLE ||
							e.button.button == SDL.SDL_BUTTON_RIGHT)
						{
							if (pendingMotion != null)
							{
								inputHandler.OnMouseInput(pendingMotion.Value);
								pendingMotion = null;
							}

							var button = MakeButton(e.button.button);

							if (e.type == SDL.SDL_EventType.SDL_MOUSEBUTTONDOWN)
								lastButtonBits |= button;
							else
								lastButtonBits &= ~button;

							var input = lockedMousePosition ?? new int2(e.button.x, e.button.y);
							var pos = EventPosition(device, input.X, input.Y);

							if (e.type == SDL.SDL_EventType.SDL_MOUSEBUTTONDOWN)
								inputHandler.OnMouseInput(new MouseInput(
									MouseInputEvent.Down, button, pos, int2.Zero, mods,
									MultiTapDetection.DetectFromMouse(e.button.button, pos)));
							else
								inputHandler.OnMouseInput(new MouseInput(
									MouseInputEvent.Up, button, pos, int2.Zero, mods,
									MultiTapDetection.InfoFromMouse(e.button.button)));
						}

						if (e.button.button == SDL.SDL_BUTTON_X1 ||
							e.button.button == SDL.SDL_BUTTON_X2)
						{
							Keycode keyCode;

							if (e.button.button == SDL.SDL_BUTTON_X1)
								keyCode = Keycode.MOUSE4;
							else
								keyCode = Keycode.MOUSE5;

							var type = e.type == SDL.SDL_EventType.SDL_MOUSEBUTTONDOWN ?
								KeyInputEvent.Down : KeyInputEvent.Up;

							var tapCount = e.type == SDL.SDL_EventType.SDL_MOUSEBUTTONDOWN ?
								MultiTapDetection.DetectFromKeyboard(keyCode, mods) :
								MultiTapDetection.InfoFromKeyboard(keyCode, mods);

							var keyEvent = new KeyInput
							{
								Event = type,
								Key = keyCode,
								Modifiers = mods,
								UnicodeChar = '?',
								MultiTapCount = tapCount,
								IsRepeat = e.key.repeat != 0
							};
							inputHandler.OnKeyInput(keyEvent);
						}

						break;
					}

					case SDL.SDL_EventType.SDL_MOUSEMOTION:
					{
						var mousePos = new int2(e.motion.x, e.motion.y);
						var input = lockedMousePosition ?? mousePos;
						var pos = EventPosition(device, input.X, input.Y);

						var delta = lockedMousePosition == null
							? EventPosition(device, e.motion.xrel, e.motion.yrel)
							: mousePos - lockedMousePosition.Value;

						pendingMotion = new MouseInput(
							MouseInputEvent.Move, lastButtonBits, pos, delta, mods, 0);

						break;
					}

					case SDL.SDL_EventType.SDL_MOUSEWHEEL:
					{
						SDL.SDL_GetMouseState(out var x, out var y);

						var pos = EventPosition(device, x, y);
						inputHandler.OnMouseInput(new MouseInput(MouseInputEvent.Scroll, MouseButton.None, pos, new int2(0, e.wheel.y), mods, 0));

						break;
					}

					case SDL.SDL_EventType.SDL_FINGERDOWN:
						if (BrowserTouchInput)
							OnFingerDown(device, inputHandler, e.tfinger, mods);
						break;

					case SDL.SDL_EventType.SDL_FINGERMOTION:
						if (BrowserTouchInput)
							OnFingerMotion(device, inputHandler, e.tfinger, mods);
						break;

					case SDL.SDL_EventType.SDL_FINGERUP:
						if (BrowserTouchInput)
							OnFingerUp(device, inputHandler, e.tfinger, mods);
						break;

					case SDL.SDL_EventType.SDL_TEXTINPUT:
					{
						var rawBytes = new byte[SDL.SDL_TEXTINPUTEVENT_TEXT_SIZE];
						unsafe { Marshal.Copy((IntPtr)e.text.text, rawBytes, 0, SDL.SDL_TEXTINPUTEVENT_TEXT_SIZE); }
						inputHandler.OnTextInput(Encoding.UTF8.GetString(rawBytes, 0, rawBytes.IndexOf((byte)0)));
						break;
					}

					case SDL.SDL_EventType.SDL_KEYDOWN:
					case SDL.SDL_EventType.SDL_KEYUP:
					{
						var keyCode = (Keycode)e.key.keysym.sym;
						var type = e.type == SDL.SDL_EventType.SDL_KEYDOWN ?
							KeyInputEvent.Down : KeyInputEvent.Up;

						var tapCount = e.type == SDL.SDL_EventType.SDL_KEYDOWN ?
							MultiTapDetection.DetectFromKeyboard(keyCode, mods) :
							MultiTapDetection.InfoFromKeyboard(keyCode, mods);

						var keyEvent = new KeyInput
						{
							Event = type,
							Key = keyCode,
							Modifiers = mods,
							UnicodeChar = (char)e.key.keysym.sym,
							MultiTapCount = tapCount,
							IsRepeat = e.key.repeat != 0
						};

						// Special case workaround for windows users
						if (e.key.keysym.sym == SDL.SDL_Keycode.SDLK_F4 && mods.HasModifier(Modifiers.Alt) &&
							Platform.CurrentPlatform == PlatformType.Windows)
							Game.Exit();
						else
							inputHandler.OnKeyInput(keyEvent);

						break;
					}
				}
			}

			if (BrowserTouchInput)
				ApplyTouchPinch();

			if (pendingMotion != null)
				inputHandler.OnMouseInput(pendingMotion.Value);
		}
	}
}
