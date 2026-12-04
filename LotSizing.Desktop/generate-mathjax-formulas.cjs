// Run with Node, passing a directory where mathjax@4.1.3 is installed.
const { readFile, mkdir, writeFile } = require('node:fs/promises');
const { createHash } = require('node:crypto');
const { createRequire } = require('node:module');
const { isAbsolute, join, resolve } = require('node:path');
const { pathToFileURL } = require('node:url');

async function generate() {
    const packageRoot = resolve(process.argv[2] ?? __dirname);
    const dependency = createRequire(join(packageRoot, 'package.json'));
    if (dependency('mathjax/package.json').version !== '4.1.3')
        throw new Error('Install mathjax@4.1.3 before regenerating the formulas.');
    const resolveComponent = createRequire(dependency.resolve('mathjax'));
    const mathJax = dependency('mathjax');
    await mathJax.init({
        loader: {
            load: ['input/tex', 'output/svg'],
            require: specifier => import(isAbsolute(specifier) ? pathToFileURL(specifier).href : pathToFileURL(resolveComponent.resolve(specifier)).href)
        },
        startup: { typeset: false },
        svg: { fontCache: 'none' }
    });

    try {
        const code = await readFile(join(__dirname, 'MathematicalPreview.Paper.cs'), 'utf8');
        const entries = [...code.matchAll(/^\s*"[\w]+"(?: or "[\w]+")* => \(\s*"([^"]+)",\s*@"((?:""|[^"])*)",/gm)];
        if (entries.length === 0)
            throw new Error('No compact formulas found.');
        const destination = join(__dirname, 'Assets', 'Formulas');
        await mkdir(destination, { recursive: true });

        for (const [, notation, literal] of entries) {
            const latex = literal.replaceAll('""', '"');
            const number = notation.match(/\((\d+\.\d+)\)$/)?.[1] ?? '';
            const key = createHash('sha256').update(latex + '\n' + number).digest('hex');
            const expression = number ? latex + '\\qquad (' + number + ')' : latex;
            const result = await mathJax.tex2svgPromise(expression, { display: true });
            const adaptor = mathJax.startup.adaptor;
            if (adaptor.tags(result, 'merror').length > 0)
                throw new Error('Invalid LaTeX: ' + expression);
            const svg = adaptor.tags(result, 'svg')[0];
            const raw = adaptor.serializeXML(svg);
            if (/data-mml-node="merror"/.test(raw) || !/<path\b/.test(raw))
                throw new Error('MathJax produced an invalid or empty formula: ' + expression);
            const [, , width, height] = adaptor.getAttribute(svg, 'viewBox').split(/\s+/).map(Number);
            if (!Number.isFinite(width) || !Number.isFinite(height) || width <= 0 || height <= 0)
                throw new Error('Invalid SVG dimensions for ' + expression);
            const output = raw.replace(/\bwidth="[^"]+"/, 'width="' + Math.ceil(width * 0.024) + '"')
                .replace(/\bheight="[^"]+"/, 'height="' + Math.ceil(height * 0.024) + '"')
                .replace(/\sstyle="[^"]*"/g, '')
                .replaceAll('currentColor', '#17283e');
            await writeFile(join(destination, key + '.svg'), output + '\n', 'utf8');
        }
        console.log('Generated ' + entries.length + ' MathJax formula images.');
    } finally {
        mathJax.done?.();
    }
}

generate().catch(error => {
    console.error(error);
    process.exitCode = 1;
});

