// Prototype-only map pan controls for the RMBO test mission. Four touch-sized buttons sit on the
// canvas edges and move the viewport a quarter of a screen per press. They belong to the active
// mission, not to a URL route: the page shows them while a Regular world is running, whether the
// mission was entered from Level Selection or the /rmbo shortcut. The game keeps its own controls;
// this overlay can be removed or hidden once camera following is implemented.

const DIRECTIONS = [
	{ direction: 'up', glyph: '▲', label: 'Pan map up', placement: 'left:50%;top:8px;transform:translateX(-50%);' },
	{ direction: 'down', glyph: '▼', label: 'Pan map down', placement: 'left:50%;bottom:8px;transform:translateX(-50%);' },
	{ direction: 'left', glyph: '◀', label: 'Pan map left', placement: 'left:8px;top:50%;transform:translateY(-50%);' },
	{ direction: 'right', glyph: '▶', label: 'Pan map right', placement: 'right:8px;top:50%;transform:translateY(-50%);' },
];

const BUTTON_STYLE =
	'position:absolute;width:56px;height:56px;padding:0;border:2px solid rgba(255,255,255,0.65);' +
	'border-radius:50%;background:rgba(18,18,18,0.72);color:#fff;font:24px/1 system-ui,sans-serif;' +
	'text-align:center;pointer-events:auto;touch-action:none;user-select:none;-webkit-user-select:none;' +
	'cursor:pointer;';

export function installRmboPanControls({ canvas, host }) {
	if (document.getElementById('rmbo-pan-controls'))
		return document.getElementById('rmbo-pan-controls');

	const controls = document.createElement('div');
	controls.id = 'rmbo-pan-controls';
	controls.setAttribute('aria-label', 'RMBO map pan test controls');
	controls.style.cssText =
		'position:fixed;z-index:15;pointer-events:none;box-sizing:border-box;display:none;';

	const buttons = new Map();
	for (const { direction, glyph, label, placement } of DIRECTIONS) {
		const button = document.createElement('button');
		button.type = 'button';
		button.dataset.pan = direction;
		button.setAttribute('aria-label', label);
		button.title = label;
		button.textContent = glyph;
		button.style.cssText = BUTTON_STYLE + placement;
		button.addEventListener('click', event => {
			event.preventDefault();
			host.PanViewport(direction);
			canvas.focus();
		});
		controls.appendChild(button);
		buttons.set(direction, button);
	}

	document.body.appendChild(controls);

	const fit = () => {
		const rect = canvas.getBoundingClientRect();
		controls.style.left = `${Math.round(rect.left)}px`;
		controls.style.top = `${Math.round(rect.top)}px`;
		controls.style.width = `${Math.round(rect.width)}px`;
		controls.style.height = `${Math.round(rect.height)}px`;
	};

	new ResizeObserver(fit).observe(canvas);
	window.addEventListener('resize', fit);
	document.addEventListener('fullscreenchange', fit);
	fit();

	const setVisible = visible => {
		controls.style.display = visible ? '' : 'none';
	};

	return { element: controls, buttons, fit, setVisible };
}
