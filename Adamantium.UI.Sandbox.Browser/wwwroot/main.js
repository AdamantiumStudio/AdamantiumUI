import { dotnet } from './_framework/dotnet.js';

// A page that marks no place is covered by the window whole.
const marked = [...document.querySelectorAll('[data-adamantium-window]')];
const boxes = (marked.length ? marked : [document.body]).map(place => {
    const box = document.createElement('div');
    box.className = 'loading';
    box.innerHTML = '<span></span>' +
        '<div role="progressbar" aria-label="Loading" aria-valuemin="0" aria-valuemax="100"><i></i></div>';
    place.append(box);
    return box;
});

function tell(text, share) {
    for (const box of boxes) {
        box.querySelector('span').textContent = text;
        const bar = box.querySelector('[role]');
        bar.classList.toggle('endless', share === undefined);
        if (share === undefined) {
            bar.removeAttribute('aria-valuenow');
        } else {
            bar.setAttribute('aria-valuenow', Math.round(share * 100));
            bar.firstChild.style.transform = `scaleX(${share})`;
        }
    }
}

function giveUp(text) {
    console.error(text);
    for (const box of boxes) {
        box.classList.add('failed');
        box.querySelector('span').textContent = text;
        box.querySelector('[role]').remove();
    }
}

// Downloads a file of the application, telling how much of all has come. The runtime and the application itself, one of
// which outweighs all the rest, are asked for first, so their sizes are known; another file's is once it is answered,
// and until then it is taken for average.
const early = new Map();
const asked = new Set();
let others = 0;
let largest = 0;
let answered = 0;
let known = 0;
let come = 0;
let most = 0;
let hasSizes = true;
async function askForTheLargest({ resources, mainAssemblyName }) {
    const files = Object.values(resources).filter(Array.isArray).flat();
    const application = files.find(file => file.virtualPath === `${mainAssemblyName}.wasm`);
    others = files.length - 2;
    const both = [resources.wasmNative[0], application].filter(file => file);
    await Promise.all(both.map(async ({ name, hash }) => {
        try {
            const response = await ask(name, `./_framework/${name}`, hash);
            if (response.ok) {
                largest += sizeOf(response);
                early.set(name, response);
            }
        } catch {
            // Asked for again in its turn, where what fails is tried anew.
        }
    }));
}

// Out of the browser's cache if it is there, as a file's name changes with what is in it - but not once it was asked
// for in vain: the cache would hand the same failure over again.
function ask(name, uri, integrity) {
    const cache = asked.has(name) ? 'reload' : 'force-cache';
    asked.add(name);
    return fetch(uri, { integrity, cache });
}

function sizeOf(response) {
    const size = Number(response.headers.get('content-length')) || 0;
    hasSizes &&= size > 0;
    return size;
}

function download(type, name, uri, integrity) {
    return type === 'dotnetjs' ? undefined : fetchCounted(name, uri, integrity);
}

async function fetchCounted(name, uri, integrity) {
    let response = early.get(name);
    early.delete(name);
    let size = response && sizeOf(response);
    if (!response) {
        response = await ask(name, uri, integrity);
        if (!response.ok || !response.body) {
            return response;
        }

        size = sizeOf(response);
        answered++;
        known += size;
    }

    // The length of a compressed file is not that of what is read: it counts once it is whole.
    const isCompressed = response.headers.has('content-encoding');
    const count = bytes => {
        come += bytes;
        if (!hasSizes) {
            tell('Loading');
            return;
        }

        const average = answered ? known / answered : 0;
        const all = largest + known + average * Math.max(others - answered, 0);
        most = Math.max(most, Math.min(come / all, 1));
        tell(`Loading ${Math.floor(most * 100)}%`, most);
    };
    const counter = new TransformStream({
        transform(chunk, next) {
            if (!isCompressed) count(chunk.byteLength);
            next.enqueue(chunk);
        },
        flush() {
            if (isCompressed) count(size);
        }
    });
    return new Response(response.body.pipeThrough(counter), { status: response.status, headers: response.headers });
}

// A window covers its place with its first frame: what was told there goes then.
new MutationObserver(() => {
    for (const box of boxes) {
        if (box.parentElement?.querySelector('canvas')?.style.visibility === 'visible') box.remove();
    }
}).observe(document.body, { subtree: true, childList: true, attributes: true, attributeFilter: ['style'] });

tell('Loading');
if (await navigator.gpu?.requestAdapter()) {
    try {
        const application = await dotnet.withModuleConfig({ onConfigLoaded: askForTheLargest })
            .withResourceLoader(download).create();
        tell('Starting');
        await application.runMain();
    } catch (error) {
        console.error(error);
        giveUp('The application could not start. The console of the browser says why.');
    }
} else {
    giveUp(navigator.gpu
        ? 'This browser found no graphics card for WebGPU, which the application is drawn with.'
        : 'This browser has no WebGPU, which the application is drawn with. Edge and Chrome have it.');
}
