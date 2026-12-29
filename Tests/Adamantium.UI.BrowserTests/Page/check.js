// Runs the sandbox's application as its own page does, and reports what its window shows and what went wrong.
import { dotnet } from './_framework/dotnet.js';

const still = 1500;
// Of one wait, not of the whole page: a slow machine may need most of it for the start alone.
const longest = 90_000;
const started = performance.now();
const place = document.getElementById('place');
const drawingsPlace = document.getElementById('drawings');
const calendarsPlace = document.getElementById('calendars');
const errors = [];
let drawings = '';
let calendars = '';
let picture = '';
let first = '';
let changed = 0;
let frames = 0;

const report = (name, text) => fetch(`/report/${name}`, { method: 'POST', body: text });
const wait = time => new Promise(resolve => setTimeout(resolve, time));

const said = console.error;
console.error = (...words) => {
    errors.push(words.join(' '));
    said(...words);
};
addEventListener('unhandledrejection', event => errors.push(`${event.reason?.stack ?? event.reason}`));

// What the canvas of a window shows, nothing unless it was drawn in this turn: it can be read only then.
function pictureOf(window) {
    const canvas = window.querySelector('canvas');
    if (!canvas || canvas.style.visibility !== 'visible') {
        return '';
    }

    const copy = document.createElement('canvas');
    copy.width = canvas.width;
    copy.height = canvas.height;
    const context = copy.getContext('2d');
    context.drawImage(canvas, 0, 0);
    return context.getImageData(0, 0, 1, 1).data[3] === 0 ? '' : copy.toDataURL('image/png');
}

function look() {
    drawings = pictureOf(drawingsPlace) || drawings;
    calendars = pictureOf(calendarsPlace) || calendars;
    const seen = pictureOf(place);
    if (!seen) {
        return;
    }

    frames++;
    first ||= seen;
    if (seen !== picture) {
        picture = seen;
        changed = performance.now();
    }
}

const schedule = window.requestAnimationFrame.bind(window);
window.requestAnimationFrame = callback => schedule(now => {
    callback(now);
    look();
});
window.ResizeObserver = class extends ResizeObserver {
    constructor(callback) {
        super((...told) => {
            callback(...told);
            look();
        });
    }
};

const devices = [];
const request = globalThis.GPUAdapter?.prototype.requestDevice;
if (request) {
    GPUAdapter.prototype.requestDevice = async function (...asked) {
        const device = await request.apply(this, asked);
        devices.push(device);
        return device;
    };
}

async function settle() {
    const asked = performance.now();
    changed = asked;
    while (performance.now() - asked < longest && (!picture || performance.now() - changed < still)) {
        await wait(100);
    }
}

try {
    dotnet.run().catch(error => errors.push(`${error?.stack ?? error}`));
    await settle();
    await report('First', picture);
    await report('Times', `${Math.round(changed - started)} ms to the last change of the picture, ${frames} frames`);

    const before = frames;
    await wait(2000);
    await report('IdleFrames', `${frames - before}`);
    await report('Drawings', drawings);
    await report('Calendars', calendars);

    first = '';
    place.style.width = '600px';
    place.style.height = '200px';
    await settle();
    await report('ResizedAtOnce', first);
    await report('Resized', picture);

    // The card is lost, as after a driver's restart: the window is drawn with the next one the browser gives.
    picture = '';
    devices.at(-1).destroy();
    await settle();
    await report('AfterLoss', picture);
    const told = errors.findIndex(error => error.includes('Device was destroyed'));
    if (told >= 0) {
        errors.splice(told, 1);
    }
} catch (error) {
    errors.push(`${error?.stack ?? error}`);
} finally {
    await report('Errors', errors.join('\n'));
    await report('End', '');
}
