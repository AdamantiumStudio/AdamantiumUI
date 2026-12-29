// What the user does on the page, told to the windows. One module with browser.js, which comes before it, and
// clipboard.js after it.
//
// Each event is told as numbers and words, which C# reads back while it is being told, and is answered with whether the
// application took it: what it leaves alone is the page's - its scrolling, its shortcuts, Tab out of the window.

// The members of PageInput, in their order.
const Input = {
    pointer: 0, wheel: 1, keyDown: 2, keyUp: 3, text: 4, compositionStarted: 5, compositionChanged: 6,
    compositionEnded: 7, focusGot: 8, focusLost: 9
};

const Phase = { move: 0, down: 1, up: 2, leave: 3, cancel: 4 };
const pointerTypes = { mouse: 0, touch: 1, pen: 2 };
const isApple = /Mac|iPhone|iPad/.test(navigator.platform);

let onInput = null;
let numbers = [];
let words = '';
let cursor = 'default';
let ghost = null;
let isFocusing = false;
let tabbedBack = false;
let pressed = null;
let pressedZoom = 1;
let mouse = 0;

document.addEventListener('keydown', event => {
    if (event.key === 'Tab') {
        tabbedBack = event.shiftKey;
    }
}, true);

function tell(shown, input, values, text = '') {
    if (!onFrame || !canvases.has(shown.id)) {
        return false;
    }

    numbers = values;
    words = text;
    return onInput(shown.id, input);
}

export const readNumbers = () => numbers;
export const readWords = () => words;
export const isOnApple = () => isApple;

/** The scale of the window pressed last: what is dragged comes out of it. */
export const getScale = () => pressed?.scale ?? devicePixelRatio;
export const getLanguages = () => Array.from(navigator.languages ?? [navigator.language]);

function modifiersOf(event) {
    return (event.shiftKey ? 1 : 0) | (event.ctrlKey ? 2 : 0) | (event.altKey ? 4 : 0) | (event.metaKey ? 8 : 0) |
        (event.getModifierState?.('AltGraph') ? 16 : 0) | (event.getModifierState?.('CapsLock') ? 32 : 0) |
        (event.getModifierState?.('NumLock') ? 64 : 0);
}

// How long ago the event was, in milliseconds: the page may have been busy since.
const ageOf = event => Math.max(0, performance.now() - event.timeStamp);

function listen(shown) {
    const { canvas } = shown;
    const text = document.createElement('input');
    shown.text = text;
    shown.isComposing = false;
    shown.isEnding = false;
    shown.taken = new Set();
    shown.mouse = 0;
    shown.isFocused = false;
    shown.isAway = false;
    shown.takesText = false;

    canvas.tabIndex = 0;
    canvas.setAttribute('role', 'application');
    canvas.style.outline = 'none';
    canvas.style.userSelect = 'none';
    canvas.style.webkitUserSelect = 'none';
    canvas.style.webkitTapHighlightColor = 'transparent';
    canvas.style.touchAction = shown.coversPage || shown.floats ? 'none' : 'manipulation';
    canvas.style.cursor = cursor;

    // Typed text goes here while an element takes it: a canvas has no input method, nor a phone's keyboard.
    text.tabIndex = -1;
    for (const name of ['autocomplete', 'autocorrect', 'autocapitalize']) {
        text.setAttribute(name, 'off');
    }

    text.spellcheck = false;
    text.style.cssText = 'position:fixed;left:0;top:0;width:1px;height:1em;padding:0;border:0;margin:0;outline:none;' +
        'opacity:0;pointer-events:none;font-size:16px';
    canvas.after(text);

    // The browser tells of points and lengths in the page's units, whatever the canvas is zoomed to.
    const inWindow = length => length / zoomOf(canvas);
    const point = (phase, take) => event => take(tell(shown, Input.pointer, [
        phase, inWindow(event.offsetX), inWindow(event.offsetY), modifiersOf(event), ageOf(event),
        pointerTypes[event.pointerType] ?? 0, event.pointerId, event.buttons, event.pressure, event.tiltX, event.tiltY,
        event.twist, event.isPrimary ? 1 : 0, inWindow(event.width), inWindow(event.height)
    ]), event);
    const follow = (isTaken, event) => isTaken ? shown.taken.add(event.pointerId) : shown.taken.delete(event.pointerId);
    const forget = (_, event) => shown.taken.delete(event.pointerId);
    canvas.addEventListener('pointermove', point(Phase.move, follow));
    canvas.addEventListener('pointerup', event => {
        point(Phase.up, forget)(event);

        // Only now is it a tap and not the beginning of the page's scrolling.
        if (event.pointerType === 'touch') {
            focusOn(shown, shown.takesText);
        }
    });
    canvas.addEventListener('pointercancel', point(Phase.cancel, forget));
    canvas.addEventListener('pointerleave', event => {
        if (event.pointerType !== 'touch') {
            point(Phase.leave, forget)(event);
        }
    });
    canvas.addEventListener('pointerdown', event => {
        pressed = shown;
        pressedZoom = zoomOf(canvas);
        if (event.pointerType === 'mouse') {
            mouse = shown.mouse = event.pointerId;
        } else if (event.pointerType === 'pen') {
            canvas.setPointerCapture(event.pointerId);
        }

        endComposition(shown);
        if (event.pointerType !== 'touch') {
            focusOn(shown, shown.takesText);
        }

        point(Phase.down, follow)(event);
    });

    // The page's own answer to a press is to move the focus and to select: both are the application's here.
    canvas.addEventListener('mousedown', event => event.preventDefault());
    canvas.addEventListener('contextmenu', event => event.preventDefault());

    // A finger the application does not take scrolls the page.
    canvas.addEventListener('touchmove', event => {
        if (shown.taken.size > 0 && event.cancelable) {
            event.preventDefault();
        }
    }, { passive: false });

    canvas.addEventListener('wheel', event => {
        const notches = (legacy, delta) => legacy ?? -delta * (event.deltaMode === 1 ? 40 : 1.2);
        if (tell(shown, Input.wheel, [inWindow(event.offsetX), inWindow(event.offsetY), modifiersOf(event),
            ageOf(event), notches(event.wheelDeltaX, event.deltaX), notches(event.wheelDeltaY, event.deltaY)])) {
            event.preventDefault();
        }
    }, { passive: false });

    for (const element of [canvas, text]) {
        element.addEventListener('keydown', event => onKeyDown(shown, event));
        element.addEventListener('keyup', event => onKeyUp(shown, event));
        element.addEventListener('focus', () => onFocus(shown, element));
        element.addEventListener('blur', event => onBlur(shown, event));
    }

    listenForText(shown);
}

const isComposing = event => event.isComposing || event.keyCode === 229;

function onKeyDown(shown, event) {
    if (isComposing(event)) {
        return;
    }

    const values = [modifiersOf(event), ageOf(event), event.repeat ? 1 : 0];
    const tellOfKey = () => tell(shown, Input.keyDown, values, `${event.code}\n${event.key}`);
    if (isPasteKey(event)) {
        holdPaste(tellOfKey);
        return;
    }

    const isTaken = tellOfKey();

    // The field types by itself, unless the key was taken or moved the focus; what a key types is told even so.
    const isInField = event.target === shown.text && document.activeElement === shown.text;
    const isAltGraph = event.getModifierState('AltGraph');
    const isHeld = event.ctrlKey || event.metaKey || event.altKey && !isApple;
    const isTyped = [...event.key].length === 1 && (isAltGraph || !isHeld) && (isTaken || !isInField);
    const isTextTaken = isTyped && tell(shown, Input.text, values, event.key);
    if (isTaken || isTextTaken || isTyped && document.activeElement !== event.target) {
        event.preventDefault();
        event.stopPropagation();
        return;
    }

    // On from the window, to what the page has beside it: the field for text would lead back to the canvas.
    if (event.key === 'Tab' && event.target === shown.text) {
        focusOn(shown);
    }
}

function onKeyUp(shown, event) {
    if (!isComposing(event) &&
        tell(shown, Input.keyUp, [modifiersOf(event), ageOf(event), 0], `${event.code}\n${event.key}`)) {
        event.preventDefault();
    }
}

function listenForText(shown) {
    const { text } = shown;
    const told = event => [0, ageOf(event), 0];
    text.addEventListener('beforeinput', event => {
        if (event.inputType.includes('Composition')) {
            return;
        }

        event.preventDefault();
        const typed = event.data ?? event.dataTransfer?.getData('text/plain');
        if (typed && (event.inputType === 'insertText' || event.inputType === 'insertReplacementText')) {
            tell(shown, Input.text, told(event), typed);
        }
    });
    text.addEventListener('compositionstart', event => {
        shown.isComposing = true;
        tell(shown, Input.compositionStarted, told(event));
    });
    text.addEventListener('compositionupdate', event => tell(shown, Input.compositionChanged, told(event), event.data));
    text.addEventListener('compositionend', event => {
        shown.isComposing = false;
        tell(shown, Input.compositionEnded, told(event));
        text.value = '';
        if (event.data) {
            tell(shown, Input.text, told(event), event.data);
        }
    });
}

// Has the text put together so far typed where it stands, before a press moves the caret or the focus.
function endComposition(shown) {
    if (shown.isComposing) {
        shown.isEnding = true;
        shown.text.blur();
        shown.text.focus({ preventScroll: true });
        shown.isEnding = false;
    }
}

function focusOn(shown, takesText = false) {
    const element = takesText ? shown.text : shown.canvas;
    if (document.activeElement === element) {
        return;
    }

    isFocusing = true;
    element.focus({ preventScroll: true });
    isFocusing = false;
}

function onFocus(shown, element) {
    const isBack = shown.isAway;
    shown.isAway = false;
    if (shown.isFocused) {
        return;
    }

    // From the keyboard, and not back from another program: the focus goes in from the end it came to.
    const isTabbed = !isFocusing && !isBack && element.matches(':focus-visible');
    shown.isFocused = true;
    tell(shown, Input.focusGot, [isTabbed ? tabbedBack ? -1 : 1 : 0]);
}

function onBlur(shown, event) {
    if (shown.isEnding || event.relatedTarget === shown.canvas || event.relatedTarget === shown.text) {
        return;
    }

    shown.isAway = !document.hasFocus();
    shown.isFocused = false;
    tell(shown, Input.focusLost, []);
}

/** Gives the window the page's focus - at the application's own wish only if the page is its, or the focus is there. */
export function activate(id) {
    const shown = canvases.get(id);
    if (shown.coversPage || Array.from(canvases.values()).some(other => other.isFocused)) {
        focusOn(shown, shown.takesText);
    }
}

/** Whether text typed now goes to an element of the window, whose caret is at a point of it. */
export function takeText(id, takesText, x, y, height) {
    const shown = canvases.get(id);
    shown.takesText = takesText;
    if (takesText) {
        // The field is beside the canvas, zoomed with the place alone.
        const { canvas, text } = shown;
        const box = canvas.getBoundingClientRect();
        const zoom = zoomOf(canvas);
        const inField = length => `${length / zoomOf(text)}px`;
        text.style.left = inField(box.left + x * zoom);
        text.style.top = inField(box.top + y * zoom);
        text.style.height = inField(height * zoom);
    }

    if (shown.isFocused) {
        focusOn(shown, takesText);
    }
}

/** Lets input methods work in the field for text; no browser has them in one for a password. */
export function enableInputMethod(id, isEnabled) {
    canvases.get(id).text.type = isEnabled ? 'text' : 'password';
}

export function captureMouse(id, isCaptured) {
    const { canvas, mouse } = canvases.get(id);
    try {
        if (isCaptured) {
            canvas.setPointerCapture(mouse);
        } else {
            canvas.releasePointerCapture(mouse);
        }
    } catch {
        // The button is up already: the browser let the mouse go by itself.
    }
}

/** Has a window hear of the mouse that carries it wherever it goes, until the button is up, whichever window it was
 * pressed in. What it is carried over is seen through it. */
export function holdMouse(id) {
    const shown = canvases.get(id);
    shown.mouse = mouse;
    captureMouse(id, true);
    shown.isCarried = true;
    applyOpacity(shown);
    for (const end of ['pointerup', 'pointercancel']) {
        addEventListener(end, () => {
            shown.isCarried = false;
            applyOpacity(shown);
        }, { once: true, capture: true });
    }
}

/** How much is seen of a window, its shadow too: 0 to 1. */
export function setOpacity(id, opacity) {
    const shown = canvases.get(id);
    shown.opacity = opacity;
    applyOpacity(shown);
}

const applyOpacity = ({ canvas, opacity, isCarried }) => canvas.style.opacity = isCarried ? opacity * 0.7 : opacity;

export function setCursor(name) {
    cursor = name;
    for (const { canvas } of canvases.values()) {
        canvas.style.cursor = name;
    }
}

/** Shows a picture under the pointer: its pixels are BGRA, each color multiplied by its alpha. */
export function showGhost(pixels, width, height, x, y) {
    if (!ghost) {
        ghost = document.createElement('canvas');
        ghost.style.cssText = 'position:fixed;left:0;top:0;pointer-events:none;z-index:2147483647';
        document.body.append(ghost);
    }

    const straight = new Uint8ClampedArray(pixels.length);
    for (let i = 0; i < pixels.length; i += 4) {
        const alpha = pixels[i + 3];
        const share = alpha ? 255 / alpha : 0;
        straight[i] = pixels[i + 2] * share;
        straight[i + 1] = pixels[i + 1] * share;
        straight[i + 2] = pixels[i] * share;
        straight[i + 3] = alpha;
    }

    ghost.width = width;
    ghost.height = height;
    ghost.style.width = `${width / devicePixelRatio}px`;
    ghost.style.height = `${height / devicePixelRatio}px`;
    ghost.getContext('2d').putImageData(new ImageData(straight, width, height), 0, 0);
    moveGhost(x, y);
}

export function moveGhost(x, y) {
    if (ghost) {
        ghost.style.transform = `translate(${x / devicePixelRatio}px, ${y / devicePixelRatio}px)`;
    }
}

export function hideGhost() {
    ghost?.remove();
    ghost = null;
}
