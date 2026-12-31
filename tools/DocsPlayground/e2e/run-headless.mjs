// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
//
// Drives the playground of a written documentation site in a headless Chromium (FR-PLT-079). On both pages it looks that nothing of .NET is downloaded before the visitor agrees, that the page of the
// operations never downloads the C# compiler, and that every example makes its slides, and its show when it has one. It also runs code with errors, stops code that does not end, and fails when a page asks another host for anything.
// No npm package is used; it needs Node.js 22 or newer.
//
//   bash eng/ci/docs-site.sh artifacts/docs-site
//   node tools/DocsPlayground/e2e/run-headless.mjs --browser <chrome-headless-shell>
//
// Options:
//   --site <dir>       the folder of one version of the site (default: artifacts/docs-site/next)
//   --browser <file>   chrome-headless-shell or Chrome / Chromium executable (POWERSHARP_SMOKE_BROWSER)
//   --tabs <count>     in how many tabs the examples in C# run side by side, default 4; those with operations run in half as many
//   --timeout <ms>     the longest wait for one step, default 120000
//   --no-sandbox       start the browser without its sandbox (always on when CI=true)
//
// Exit code: 0 passed, 1 failed.

import { existsSync, mkdtempSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { parseArgs } from 'node:util';
import { connect, startBrowser, startStaticServer } from '../../../tests/PowerSharp.Smoke.Browser/headless.mjs';

const { values: options } = parseArgs({
    options: {
        site: { type: 'string', default: join(import.meta.dirname, '..', '..', '..', 'artifacts', 'docs-site', 'next') },
        browser: { type: 'string', default: process.env.POWERSHARP_SMOKE_BROWSER ?? '' },
        tabs: { type: 'string', default: '4' },
        timeout: { type: 'string', default: '120000' },
        'no-sandbox': { type: 'boolean', default: process.env.CI === 'true' },
    },
});

function check(condition, message) {
    if (!condition) {
        throw new Error(message);
    }
}

/** Opens a page of the playground in a tab of its own and lets the test use it like a visitor. */
async function open(endpoint, origin, name) {
    const target = await (await fetch(`http://${endpoint}/json/new?about:blank`, { method: 'PUT' })).json();
    const tab = await connect(target.webSocketDebuggerUrl);
    const requests = [];
    const failures = [];
    tab.onEvent(({ method, params }) => {
        if (method === 'Network.requestWillBeSent') {
            requests.push(params.request.url);
        } else if (method === 'Runtime.exceptionThrown') {
            failures.push(params.exceptionDetails.exception?.description ?? params.exceptionDetails.text);
        } else if (method === 'Runtime.consoleAPICalled' && params.type === 'error') {
            failures.push(params.args.map((arg) => arg.description ?? arg.value).join(' '));
        }
    });
    const evaluate = async (expression) => {
        const { result, exceptionDetails } = await tab.send('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true });
        check(exceptionDetails === undefined, exceptionDetails?.exception?.description ?? exceptionDetails?.text);
        return result.value;
    };
    const until = async (what, expression) => {
        const end = Date.now() + Number(options.timeout);
        for (;;) {
            check(failures.length === 0, `${name}: ${failures[0]}`);
            const answer = await evaluate(expression);
            if (answer) {
                return answer;
            }
            check(Date.now() < end, `${name}: waited too long for ${what}.`);
            await new Promise((next) => setTimeout(next, 100));
        }
    };
    for (const domain of ['Runtime', 'Network', 'Page']) {
        await tab.send(`${domain}.enable`);
    }
    // The files of the runtime are requested in the worker, which is a target of its own, so the server says what it was asked for.
    await tab.send('Page.navigate', { url: `${origin}/playground/${name}/` });
    await until('the page', `document.querySelector('.warning .button')?.disabled === false`);
    return {
        name,
        requests,
        evaluate,
        until,
        close: () => tab.close(),
        choose: (id) => evaluate(`document.getElementById(${JSON.stringify(id)}).click()`),
        write: (text) => evaluate(`(() => { const field = document.querySelector('.paper textarea'); field.value = ${JSON.stringify(text)}; field.dispatchEvent(new Event('input')); })()`),
        press: async (label) => {
            await until(`the button ${label}`, `[...document.querySelectorAll('.play button')].some((button) => button.textContent.startsWith(${JSON.stringify(label)}) && !button.disabled)`);
            await evaluate(`[...document.querySelectorAll('.play button')].find((button) => button.textContent.startsWith(${JSON.stringify(label)})).click()`);
        },
        /** Waits for the end of a run and says what the page shows then. */
        result: async () => {
            await until('the end of the run', `[...document.querySelectorAll('.bar .go')].some((button) => button.textContent === 'Run') && [...document.querySelectorAll('.result img')].every((image) => image.complete)`);
            return evaluate(`({
                state: document.querySelector('.state').textContent,
                problems: [...document.querySelectorAll('.problems li')].map((item) => item.textContent.replace(/\\s+/g, ' ').trim()),
                files: [...document.querySelectorAll('.made a')].map((link) => link.download),
                output: document.querySelector('.output')?.textContent ?? '',
                width: document.querySelector('.result figure img')?.src.startsWith('blob:') ? document.querySelector('.result figure img').naturalWidth : 0,
                isShow: document.querySelector('.result iframe')?.src.startsWith('blob:') ?? false,
            })`);
        },
    };
}

/** Runs every example, or in one of several tabs those of its share. */
async function runExamples(page, asked, tab = 0, tabs = 1) {
    const examples = JSON.parse(readFileSync(join(options.site, 'content', 'playground', `${page.name}.json`), 'utf8')).examples.filter((_, index) => index % tabs === tab);
    let isFirst = true;
    const wrong = [];
    for (const { id, name, show } of examples) {
        const began = Date.now();
        await page.choose(id);
        if (isFirst) {
            check(!asked().some((path) => path.includes('/playground/app/')), `${page.name}: the page downloads .NET before the visitor agrees.`);
        }
        await page.press(isFirst ? 'Download' : 'Run');
        isFirst = false;
        const result = await page.result();
        console.log(`PLAYGROUND ${page.name}, ${name}: ${result.state} (${((Date.now() - began) / 1000).toFixed(1)} s)`);
        const isRight = (show ? result.isShow : result.width > 0) && result.files.length > 0 && (result.problems.length > 0) === (page.name === 'operations' && id === 'a-refused-batch');
        if (!isRight) {
            wrong.push(`${page.name}, ${name}: ${JSON.stringify(result)}`);
        }
    }
    check(wrong.length === 0, wrong.join('\n'));
}

/** Runs code with errors and code that does not end. */
async function testErrors(page) {
    await page.write('Console.WriteLine("no");\nint x = "text";\n');
    await page.press('Download');
    let result = await page.result();
    check(result.width === 0 && result.problems.length === 1 && /^error\s*Line 2\s*CS0029/.test(result.problems[0]), `An error of the compiler is shown as ${JSON.stringify(result)}`);

    await page.write('Console.WriteLine("before");\nawait Task.Delay(10);\nthrow new InvalidOperationException("Stop here");\n');
    await page.press('Run');
    result = await page.result();
    check(result.output.startsWith('before') && /^error\s*InvalidOperationException\s*Stop here/.test(result.problems[0]), `An exception is shown as ${JSON.stringify(result)}`);

    await page.write('while (true) { }\n');
    await page.press('Run');
    await new Promise((next) => setTimeout(next, 1500));
    await page.press('Stop');
    result = await page.result();
    check(result.state.startsWith('Stopped'), `After the stop the page says "${result.state}".`);

    await page.press('Undo');
    await page.press('Run');
    result = await page.result();
    check((result.isShow || result.width > 0) && result.problems.length === 0, `After a stop an example gives ${JSON.stringify(result)}`);
    console.log('PLAYGROUND csharp, errors and stop: ok');
}

async function main() {
    check(existsSync(options.browser), 'Name a Chromium with --browser or POWERSHARP_SMOKE_BROWSER.');
    check(existsSync(join(options.site, 'playground', 'app', 'worker.js')), `There is no site with a playground in ${options.site}.`);
    const folder = mkdtempSync(join(tmpdir(), 'powersharp-playground-'));
    // Each page has a server of its own, which knows what the page and its worker asked for.
    const servers = [];
    let browser;
    try {
        browser = await startBrowser({ browser: options.browser, noSandbox: options['no-sandbox'] }, join(folder, 'profile'));
        const drive = async (name, test) => {
            const { server, port } = await startStaticServer(options.site);
            servers.push(server);
            const paths = [];
            server.on('request', (request) => paths.push(request.url));
            const origin = `http://127.0.0.1:${port}`;
            const page = await open(browser.endpoint, origin, name);
            try {
                await test(page, () => paths);
                const elsewhere = page.requests.filter((url) => !url.startsWith(`${origin}/`) && !/^(blob|data):/.test(url));
                check(elsewhere.length === 0, `${name} asks elsewhere: ${elsewhere.join(' ')}`);
                check(paths.some((path) => path.includes('Microsoft.CodeAnalysis')) === (name === 'csharp'), `${name}: only the page for C# downloads the compiler.`);
            } finally {
                page.close();
            }
        };
        const tabs = Number(options.tabs);
        const runs = await Promise.allSettled([
            ...Array.from({ length: tabs }, (_, tab) => drive('csharp', (page, asked) => runExamples(page, asked, tab, tabs))),
            drive('csharp', testErrors),
            ...Array.from({ length: Math.ceil(tabs / 2) }, (_, tab) => drive('operations', (page, asked) => runExamples(page, asked, tab, Math.ceil(tabs / 2)))),
        ]);
        const wrong = runs.filter((run) => run.status === 'rejected').map((run) => run.reason.message);
        check(wrong.length === 0, wrong.join('\n'));
        console.log('PLAYGROUND PASS');
    } finally {
        browser?.child.kill();
        for (const server of servers) {
            server.close();
            server.closeAllConnections();
        }
        // The browser may still hold files for a moment; a folder that stays must not change the result.
        try {
            rmSync(folder, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 });
        } catch {
            // Ignored on purpose.
        }
    }
}

try {
    await main();
} catch (error) {
    console.log(`PLAYGROUND FAILED ${error instanceof Error ? error.message : error}`);
    process.exitCode = 1;
}
