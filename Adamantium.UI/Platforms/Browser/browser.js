// The page's half of Adamantium.UI.Platforms.Browser: a canvas for each window, and the page's frames.

const canvases = new Map();
const steps = [];
let onSized = null;
let onRate = null;
let onFrame = null;
let frame = 0;
let timer = 0;
let previous = 0;
let rate = 60;
let topmost = 1000;

const exactPixels = { box: 'device-pixel-content-box' };
const sizes = new ResizeObserver(entries => {
    for (const entry of entries) {
        const shown = canvases.get(Number(entry.target.dataset.adamantiumCanvas));
        const exact = entry.devicePixelContentBoxSize?.[0];
        if (shown && exact) {
            shown.pixels = { width: exact.inlineSize, height: exact.blockSize };
        }
    }

    sizeAll();
});

// CSS zoom changes the canvas's size in its own units, though it takes as many pixels as before.
const zooms = new ResizeObserver(() => sizeAll());

// Browser zoom changes the scale alone, which no observer tells of.
addEventListener('resize', () => sizeAll());

// A window opened from another one takes a place within that one's, where there is one for it.
function findPlace(name) {
    const free = place => !place.querySelector(':scope > canvas[data-adamantium-canvas]');
    const findIn = part => {
        const places = Array.from(part.querySelectorAll('[data-adamantium-window]')).filter(free);
        return places.find(place => place.dataset.adamantiumWindow === name) ??
            places.find(place => place.dataset.adamantiumWindow === '');
    };
    const opener = document.activeElement?.closest('[data-adamantium-window]');
    return (opener && findIn(opener)) ?? findIn(document);
}

// How many times CSS zoom enlarges what an element shows: a window grows with its place, popups and all.
const zoomOf = element => element.currentCSSZoom ?? 1;

// A floating window takes whole physical pixels and stands at whole ones. Else the page gives its canvas a pixel more
// in one place than in another, and carried, it is emptied and drawn anew at every step.
function toWholePixels(canvas, length) {
    const scale = devicePixelRatio * zoomOf(canvas);
    return Math.round(length * scale) / scale;
}

// How large the canvas is on the page. In a part that is not shown, a closed tab, it is as large as it was asked to be.
function measure(canvas) {
    if (canvas.getClientRects().length > 0) {
        return canvas.getBoundingClientRect();
    }

    const asked = length => length.endsWith('px') ? parseFloat(length) * zoomOf(canvas) : 0;
    return { width: asked(canvas.style.width), height: asked(canvas.style.height) };
}

// Gives the canvas as many pixels as it takes on the screen; true when that is another size or scale than it had.
function fitPixels(shown) {
    const { canvas, pixels } = shown;
    const scale = devicePixelRatio * zoomOf(canvas);
    const box = measure(canvas);
    const count = (exact, measured) => Math.max(1,
        Math.abs(exact - measured * devicePixelRatio) < 1 ? exact : Math.round(measured * devicePixelRatio));
    const width = count(pixels?.width, box.width);
    const height = count(pixels?.height, box.height);
    if (canvas.width === width && canvas.height === height && shown.scale === scale) {
        return false;
    }

    canvas.width = width;
    canvas.height = height;
    shown.scale = scale;
    return true;
}

function sizeAll() {
    let changed = false;
    for (const [id, shown] of canvases) {
        if (fitPixels(shown)) {
            onSized(id);
            changed = true;
        }
    }

    // Drawn within this turn: a canvas that got another size is empty until then.
    if (changed && onFrame) {
        runFrame();
    }
}

// The page's rate is the shortest step between frames that follow each other; a frame that took long only skips some.
// The third shortest of them: one or two may be told early.
function noteStep(now) {
    if (previous && now > previous) {
        steps.push(now - previous);
    }

    if (steps.length === 30) {
        const told = 1000 / steps.sort((a, b) => a - b)[2];
        steps.length = 0;
        if (Math.abs(told - rate) > rate * 0.05) {
            rate = told;
            onRate(rate);
        }
    }
}

function letGoOfFrame() {
    cancelAnimationFrame(frame);
    clearTimeout(timer);
    frame = 0;
    timer = 0;
}

function runFrame(now = 0) {
    letGoOfFrame();
    if (now) {
        noteStep(now);
    }

    const wait = onFrame();
    previous = wait === 0 ? now : 0;
    if (wait < 0) {
        onFrame = null;
        letGoOfFrame();
    } else if (wait === 0) {
        requestFrame();
    } else if (!frame) {
        timer = setTimeout(requestFrame, wait);
    }
}

export function requestFrame() {
    if (!frame && onFrame) {
        frame = requestAnimationFrame(runFrame);
    }
}

export function start(sized, rated, told, run) {
    onSized = sized;
    onRate = rated;
    onInput = told;
    onFrame = run;
    requestFrame();
}

export function openCanvas(id, name, width, height, floats) {
    const canvas = document.createElement('canvas');
    canvas.dataset.adamantiumCanvas = id;
    const { style } = canvas;
    style.display = 'block';
    style.visibility = 'hidden';
    const place = floats ? null : findPlace(name);
    if (place) {
        style.width = width > 0 ? `${width}px` : '100%';
        style.height = height > 0 ? `${height}px` : '100%';
        style.maxWidth = '100%';
    } else if (floats) {
        style.position = 'fixed';
        style.maxWidth = `calc(100vw / ${pressedZoom})`;
        style.maxHeight = `calc(100vh / ${pressedZoom})`;
        style.boxShadow = '0 8px 28px rgba(0, 0, 0, 0.4)';
        style.zIndex = ++topmost;

        // As large as the window it came out of is shown; the page's own zoom it has already.
        style.zoom = pressedZoom / zoomOf(document.body);
    } else {
        style.position = 'fixed';
        if (canvases.size > 0) {
            style.zIndex = ++topmost;
        }

        style.inset = '0';
        style.width = '100%';
        style.height = '100%';
    }

    (place ?? document.body).append(canvas);
    if (floats) {
        style.width = `${toWholePixels(canvas, width)}px`;
        style.height = `${toWholePixels(canvas, height)}px`;
    }

    const shown = {
        id, canvas, coversPage: !place && !floats, floats, pixels: null, scale: 0, opacity: 1, isCarried: false
    };
    canvases.set(id, shown);
    fitPixels(shown);
    listen(shown);
    try {
        sizes.observe(canvas, exactPixels);
    } catch {
        sizes.observe(canvas);
    }

    zooms.observe(canvas);

    return !place;
}

// Moves a floating window, its corner given in physical pixels; enough of it stays on the page to be taken again.
export function placeCanvas(id, left, top) {
    const { canvas } = canvases.get(id);
    const { width } = canvas.getBoundingClientRect();
    const zoom = zoomOf(canvas);
    const [x, y] = [left / devicePixelRatio, top / devicePixelRatio];
    const within = (value, least, most) => Math.min(Math.max(value, least), most);
    canvas.style.left = `${toWholePixels(canvas, within(x, 60 - width, innerWidth - 60) / zoom)}px`;
    canvas.style.top = `${toWholePixels(canvas, within(y, 0, innerHeight - 30) / zoom)}px`;
}

export function raiseCanvas(id) {
    const { canvas, floats } = canvases.get(id);
    if (floats) {
        canvas.style.zIndex = ++topmost;
    }
}

export function getSize(id) {
    const { canvas, scale } = canvases.get(id);
    return [canvas.width, canvas.height, scale];
}

export function closeCanvas(id) {
    const { canvas, text } = canvases.get(id);
    sizes.unobserve(canvas);
    zooms.unobserve(canvas);
    if (pressed?.id === id) {
        pressed = null;
    }

    canvases.delete(id);
    text.remove();
    canvas.remove();
}

export function showCanvas(id, isShown) {
    canvases.get(id).canvas.style.visibility = isShown ? 'visible' : 'hidden';
}

export function sizeCanvas(id, width, height) {
    const shown = canvases.get(id);
    if (!shown.coversPage) {
        const take = length => shown.floats ? toWholePixels(shown.canvas, length) : length;
        shown.canvas.style.width = `${take(width)}px`;
        shown.canvas.style.height = `${take(height)}px`;
        fitPixels(shown);
    }
}

export function setTitle(id, title) {
    if (canvases.get(id).coversPage) {
        document.title = title;
    }
}

// Where the canvas is on the page's visible part, in physical pixels.
export function findCorner(id) {
    const box = canvases.get(id).canvas.getBoundingClientRect();
    return [box.left * devicePixelRatio, box.top * devicePixelRatio];
}
