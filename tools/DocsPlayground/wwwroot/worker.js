// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
//
// The worker of the playground. It starts the .NET WebAssembly runtime and runs the program once for each step (see Program.cs), so the page stays free and can end a program that does not stop.
// The page sends { kind, text, deck } with kind "code", "operations" or "markdown", and the address of a deck for operations. The worker answers with
//   { type: "loading", done, total }         files of the runtime
//   { type: "ready" }                        everything is loaded, and the input is being run
//   { type: "outcome", outcome, files }      Outcome.cs, and the files that the input made as { name, bytes }
//   { type: "slide", index, svg }            a slide, one after the other
//   { type: "show", html }                   a page that plays the deck, when it has more than one slide or moves
//   { type: "done" }                         or
//   { type: "failed", message }
//
// program.json says where the large files are. They are beside this file, or in a folder of another host, where a later build takes their place (eng/release/playground-files.sh). The scripts are always
// beside this file, so no other host can run code in the page, and the content of every other file is checked: .NET has the hashes of its own files, and program.json those of the rest.

const names = { code: '/Program.cs', operations: '/operations.json', markdown: '/document.md' };
const compiler = ['_framework/Microsoft.CodeAnalysis.wasm', '_framework/Microsoft.CodeAnalysis.CSharp.wasm', 'references.zip'];
const mostSlides = 30;
let errors = [];
let starting;
let hasCompiler = false;

const loading = { done: 0, total: 0, more: 0, moreDone: 0 };
function tell() {
    postMessage({ type: 'loading', done: loading.done + loading.moreDone, total: loading.total + loading.more });
}

async function read(url, integrity = '') {
    const answer = await fetch(url, { integrity });
    if (!answer.ok) {
        throw new Error(`${url} could not be loaded (${answer.status}).`);
    }
    return new Uint8Array(await answer.arrayBuffer());
}

let program;
async function find() {
    // Asked for anew each time, because the files of an older version may be in the cache of the browser.
    const answer = await fetch(new URL('program.json', import.meta.url), { cache: 'no-cache' });
    if (!answer.ok) {
        throw new Error(`The playground could not be loaded (${answer.status}).`);
    }
    const found = await answer.json();
    return { ...found, from: new URL(found.from, import.meta.url) };
}

/** The address of a large file. With a part of its hash it is another one for every content, so a cache can keep the file. */
function address(url, { from, integrity }) {
    const found = new URL(url, from);
    if (integrity[url] !== undefined) {
        const bytes = Uint8Array.from(atob(integrity[url].slice('sha256-'.length)), (c) => c.charCodeAt(0));
        found.searchParams.set('v', [...bytes.subarray(0, 8)].map((byte) => byte.toString(16).padStart(2, '0')).join(''));
    }
    return found;
}

/** What to say when something could not be loaded: the files that an open page knows are gone after two more builds. */
async function explain(error) {
    const [known, now] = await Promise.all([program, find()]).catch(() => [undefined, undefined]);
    return known?.version === now?.version ? error : new Error('There is a newer version of this page. Load it again to use the playground.');
}

async function start() {
    const files = await program;
    const { version } = files;
    const script = (url) => version === '' ? url : `${url}?v=${version}`;
    const { dotnet } = await import(script('./_framework/dotnet.js'));
    return dotnet
        .withDiagnosticTracing(false)
        // The address of a file changes with its content, so the browser need not ask again for it.
        .withConfig({ disableNoCacheFetch: version !== '' })
        .withResourceLoader((type, name, url) => name.endsWith('.wasm') ? address(`_framework/${name}`, files).href : name.endsWith('.js') ? script(url) : null)
        .withModuleConfig({
            print: () => { },
            printErr: (line) => errors.push(line),
            onDownloadResourceProgress: (done, total) => {
                loading.done = done;
                loading.total = total;
                tell();
            },
        })
        .create();
}

/** Fetches the compiler beside the runtime. Only C# needs it. */
async function fetchCompiler() {
    loading.more = compiler.length;
    const files = await program;
    return Promise.all(compiler.map(async (url) => {
        const bytes = await read(address(url, files), files.integrity[url]);
        loading.moreDone += 1;
        tell();
        return [url.split('/').at(-1), bytes];
    }));
}

async function prepare(kind) {
    program ??= find();
    starting ??= start();
    const [runtime, parts] = await Promise.all([starting, kind === 'code' && !hasCompiler ? fetchCompiler() : []]).catch(async (error) => { throw await explain(error); });
    const files = runtime.Module.FS;
    if (parts.length > 0) {
        files.mkdirTree('/compiler');
        for (const [name, bytes] of parts) {
            files.writeFile(`/compiler/${name}`, bytes);
        }
        hasCompiler = true;
    }
    return { runtime, files };
}

/** Makes a folder empty. */
function clear(files, folder) {
    if (files.analyzePath(folder).exists) {
        for (const name of files.readdir(folder).filter((entry) => entry !== '.' && entry !== '..')) {
            const path = `${folder}/${name}`;
            if (files.isDir(files.stat(path).mode)) {
                clear(files, path);
                files.rmdir(path);
            } else {
                files.unlink(path);
            }
        }
    } else {
        files.mkdirTree(folder);
    }
}

// Not onmessage: dotnet.js is loaded later than this line, and takes a worker that has one for a thread of a program with threads.
addEventListener('message', async ({ data: { kind, text, deck } }) => {
    try {
        const { runtime, files } = await prepare(kind);
        const step = async (...args) => {
            errors = [];
            const code = await runtime.runMain(undefined, args);
            if (code !== 0) {
                console.error(errors.join('\n'));
                throw new Error(errors[0] || `The program ended with ${code}.`);
            }
        };
        postMessage({ type: 'ready' });
        // A fresh folder for every run.
        clear(files, '/work');
        files.chdir('/work');
        const given = deck === undefined ? undefined : new URL(deck).pathname.split('/').at(-1);
        if (given !== undefined) {
            files.writeFile(`/work/${given}`, await read(deck));
        }
        files.writeFile(names[kind], text);
        await step(kind, names[kind], '/outcome.json', ...(kind === 'operations' && given !== undefined ? [given] : []));
        const outcome = JSON.parse(files.readFile('/outcome.json', { encoding: 'utf8' }));
        const made = outcome.files.map((name) => ({ name, bytes: files.readFile(`/work/${name}`) }));
        postMessage({ type: 'outcome', outcome, files: made }, made.map((file) => file.bytes.buffer));
        // The show comes first, because drawing many slides takes long. One slide that moves needs no picture beside its show.
        if (outcome.isShow) {
            await step('play', '/show.html');
            postMessage({ type: 'show', html: files.readFile('/show.html', { encoding: 'utf8' }) });
        }
        const pictures = outcome.isShow && outcome.slides.length === 1 ? 0 : Math.min(outcome.slides.length, mostSlides);
        for (let index = 0; index < pictures; index += 1) {
            await step('draw', String(index), '/slide.svg');
            postMessage({ type: 'slide', index, svg: files.readFile('/slide.svg', { encoding: 'utf8' }) });
        }
        postMessage({ type: 'done' });
    } catch (error) {
        postMessage({ type: 'failed', message: error?.message ?? (error?.errno === undefined ? String(error) : `The file system of the page says ${error.errno}.`) });
    }
});
