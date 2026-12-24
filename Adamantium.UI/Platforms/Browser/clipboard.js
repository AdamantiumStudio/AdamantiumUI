// The clipboard of the page. One module with browser.js and input.js, which come before it.
//
// A page may not read the clipboard at once. It is handed the text as the user presses the paste keys - so the press is
// held until then - and asks the browser for it at any other time, which asks the user.

let clip = { text: '', html: '' };
let heldPaste = null;
let isPasting = false;

/** What was pasted or copied here last; within a press of the paste keys, what the clipboard has. */
export const getClipboardText = () => clip.text;
export const getClipboardHtml = () => clip.html;

/** Whether the paste keys are being told of: what the clipboard has is known then. */
export const isPasteTold = () => isPasting;

export function setClipboard(text, html) {
    clip = { text, html };
    const { clipboard } = navigator;
    if (!clipboard) {
        copyByCommand();
        return;
    }

    const written = html
        ? clipboard.write([new ClipboardItem({
            'text/plain': asBlob(text, 'text/plain'), 'text/html': asBlob(html, 'text/html')
        })])
        : clipboard.writeText(text);
    written.catch(copyByCommand);
}

/** Asks the browser what the clipboard has; what was copied here last where the user or the browser refuses. */
export async function readClipboard() {
    try {
        const text = await navigator.clipboard.readText();
        if (text !== clip.text) {
            clip = { text, html: '' };
        }
    } catch {
        // Refused: the application still has its own.
    }

    return clip.text;
}

function asBlob(text, type) {
    return new Blob([text], { type });
}

// How a page not served over https copies.
function copyByCommand() {
    const give = event => {
        event.clipboardData.setData('text/plain', clip.text);
        if (clip.html) {
            event.clipboardData.setData('text/html', clip.html);
        }

        event.preventDefault();
        event.stopImmediatePropagation();
    };
    document.addEventListener('copy', give, true);
    document.execCommand('copy');
    document.removeEventListener('copy', give, true);
}

function isPasteKey(event) {
    if (event.altKey) {
        return false;
    }

    // The letter where the layout has one, its place where the layout has no Latin letters.
    const isLetter = event.key.toLowerCase() === 'v' || event.code === 'KeyV' && !/^[a-z]$/i.test(event.key);
    const isHeld = isApple ? event.metaKey : event.ctrlKey;
    return isHeld ? isLetter : event.shiftKey && event.key === 'Insert';
}

// The browser tells of the paste right after the press, before any other turn of the page.
function holdPaste(tellOfKey) {
    heldPaste = tellOfKey;
    setTimeout(() => tellOfPaste(null));
}

function tellOfPaste(data) {
    const tellOfKey = heldPaste;
    heldPaste = null;
    if (!tellOfKey) {
        return false;
    }

    if (data) {
        clip = { text: data.getData('text/plain'), html: data.getData('text/html') };
    }

    isPasting = data !== null;
    try {
        tellOfKey();
    } finally {
        isPasting = false;
    }

    return true;
}

document.addEventListener('paste', event => {
    if (tellOfPaste(event.clipboardData)) {
        event.preventDefault();
        event.stopPropagation();
    }
}, true);
