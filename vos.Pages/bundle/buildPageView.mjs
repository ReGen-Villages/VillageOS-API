import { createRequire } from 'node:module';
import { readFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath, pathToFileURL } from 'node:url';
import path from 'node:path';

const here = path.dirname(fileURLToPath(import.meta.url));
const trellis = path.resolve(here, '../../vos.Trellis');
const viewPath = path.resolve(here, '../page-view.html');
const checkFlag = process.argv.indexOf('--check');

const { build } = await import(pathToFileURL(createRequire(path.join(trellis, 'package.json')).resolve('vite')).href);

const { output } = await build({
  root: trellis,
  configFile: path.join(trellis, 'vite.page-view.config.ts'),
  logLevel: 'warn',
});

const theOnly = (what, files) => {
  if (files.length !== 1) throw new Error(`The view builds to ${files.length} ${what} files instead of one.`);
  return files[0];
};
const assetsEndingIn = (ending) => output.filter((file) => file.type === 'asset' && file.fileName.endsWith(ending));
const page = String(theOnly('page', assetsEndingIn('.html')).source);
const styles = String(theOnly('style', assetsEndingIn('.css')).source);
const script = theOnly('script', output.filter((file) => file.type === 'chunk')).code;

// Inside a script element the browser ends the script at the first closing tag, even one inside a text.
const scriptWithoutAClosingTag = script.replaceAll('</script', '<\\/script').replaceAll('<!--', '<\\!--');
// The replacements are functions, because a dollar sign in a replacement text has a meaning of its own.
const view = page
  .replace(/<link[^>]*rel="stylesheet"[^>]*>/, () => `<style>${styles}</style>`)
  .replace(/<script[^>]*\ssrc="[^"]*"[^>]*><\/script>/, () => `<script type="module">${scriptWithoutAClosingTag}</script>`);

if (checkFlag === -1) {
  writeFileSync(viewPath, view);
} else {
  const checked = path.resolve(process.argv[checkFlag + 1] ?? viewPath);
  if (readFileSync(checked, 'utf8') !== view) {
    console.error(`${checked} is not what the page view builds to. Run: node vos.Pages/bundle/buildPageView.mjs`);
    process.exit(1);
  }
}
