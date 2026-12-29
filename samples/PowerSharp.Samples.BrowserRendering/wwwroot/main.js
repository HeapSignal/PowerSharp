// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
//
// The page of the sample. It starts the .NET WebAssembly runtime and runs the program once for each step (see Program.cs). Files go through the file system that the runtime
// has in memory, `Module.FS` of Emscripten.

import { dotnet } from './_framework/dotnet.js';
import { show, widthInPixels } from './canvas.js';

const input = document.getElementById('file');
const previous = document.getElementById('previous');
const next = document.getElementById('next');
const status = document.getElementById('status');
const canvas = document.getElementById('slide');
const found = document.getElementById('found');
const diagnostics = document.getElementById('diagnostics');

let errors = [];
let slides = 0;
let number = 0;
let isBusy = true;

const runtime = await dotnet
    .withDiagnosticTracing(false)
    .withModuleConfig({ printErr: (line) => errors.push(line) })
    .create();
const files = runtime.Module.FS;

/** Runs one step of the program, and throws what it wrote as an error. */
async function run(...args) {
    errors = [];
    const code = await runtime.runMain(undefined, args);
    if (code !== 0) {
        throw new Error(errors.join('\n') || `The program ended with ${code}.`);
    }
}

/** Takes a file out of the memory of the runtime. */
function take(path) {
    const bytes = files.readFile(path);
    files.unlink(path);
    return bytes;
}

const takeAnswer = () => JSON.parse(new TextDecoder().decode(take('/answer.json')));

/** There is one thread, so the page can only draw between two steps. */
const letThePageDraw = () => new Promise((resolve) => setTimeout(resolve));

async function open(file) {
    status.textContent = `Opening ${file.name}…`;
    await letThePageDraw();
    files.writeFile('/deck.pptx', new Uint8Array(await file.arrayBuffer()));
    try {
        await run('open', '/deck.pptx', '/answer.json');
    } finally {
        files.unlink('/deck.pptx');
    }
    slides = takeAnswer().slides;
    number = Math.min(1, slides);
    canvas.hidden = slides === 0;
    if (slides === 0) {
        status.textContent = 'The presentation has no slides.';
    }
}

/** Draws the current slide as large as the canvas is now. */
async function draw() {
    status.textContent = `Drawing slide ${number} of ${slides}…`;
    await letThePageDraw();
    await run('draw', String(number), String(widthInPixels(canvas)), '/slide.rgba', '/answer.json');
    const answer = takeAnswer();
    show(canvas, take('/slide.rgba'), answer.width, answer.height);
    canvas.setAttribute('aria-label', `Slide ${number} of ${slides}`);
    diagnostics.replaceChildren(...answer.diagnostics.map((text) => {
        const item = document.createElement('li');
        item.textContent = text;
        return item;
    }));
    found.hidden = answer.diagnostics.length === 0;
    status.textContent = `Slide ${number} of ${slides}: ${answer.width} × ${answer.height} pixels in ${answer.milliseconds.toFixed(0)} ms`;
}

/** Does one thing at a time, says what went wrong, and draws again when the canvas has another size by then. */
async function work(action) {
    isBusy = true;
    input.disabled = previous.disabled = next.disabled = true;
    try {
        await action();
        while (slides > 0 && canvas.width !== widthInPixels(canvas)) {
            await draw();
        }
    } catch (error) {
        status.textContent = `That did not work: ${error instanceof Error ? error.message : error}`;
    } finally {
        isBusy = false;
        input.disabled = false;
        previous.disabled = number <= 1;
        next.disabled = number >= slides;
    }
}

function turn(by) {
    number += by;
    return work(draw);
}

input.addEventListener('change', () => {
    const [file] = input.files;
    if (file !== undefined) {
        void work(async () => {
            await open(file);
            if (slides > 0) {
                await draw();
            }
        });
    }
});
previous.addEventListener('click', () => void turn(-1));
next.addEventListener('click', () => void turn(1));

// A window of another size, a zoom of the page or a screen with other pixels.
const drawAgain = () => {
    if (!isBusy && slides > 0 && canvas.width !== widthInPixels(canvas)) {
        void work(draw);
    }
};
new ResizeObserver(drawAgain).observe(canvas);
window.addEventListener('resize', drawAgain);

await work(async () => {
    await run('license', '/OFL.txt');
    document.getElementById('license').href = URL.createObjectURL(new Blob([take('/OFL.txt')], { type: 'text/plain' }));
    status.textContent = 'Ready';
});
