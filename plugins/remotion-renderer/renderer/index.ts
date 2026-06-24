/**
 * Remotion CLI renderer.
 * Receives a GPT-generated .tsx file, wraps it in a Remotion Root,
 * bundles with webpack, renders VP8/RGBA WebM (alpha channel for ffmpeg overlay).
 *
 * Usage:
 *   tsx renderer/index.ts \
 *     --comp-file /tmp/comp-xxx.tsx \
 *     --comp-id   CountdownTimer \
 *     --output    /tmp/motion-yyy.webm \
 *     --frames    150 --fps 30 --width 1920 --height 1080
 */

import { bundle } from '@remotion/bundler';
import { renderMedia, selectComposition } from '@remotion/renderer';
import { parseArgs } from 'node:util';
import { resolve } from 'node:path';
import { writeFile, unlink } from 'node:fs/promises';

const { values } = parseArgs({
  options: {
    'comp-file': { type: 'string' },
    'comp-id':   { type: 'string' },
    output:      { type: 'string' },
    frames:      { type: 'string' },
    fps:         { type: 'string' },
    width:       { type: 'string' },
    height:      { type: 'string' },
  },
});

const compFile = values['comp-file'];
const compId   = values['comp-id'];
const output   = values.output;

if (!compFile || !compId || !output || !values.frames || !values.fps || !values.width || !values.height) {
  console.error(
    'Usage: tsx renderer/index.ts --comp-file <path> --comp-id <id>' +
    ' --output <path> --frames <n> --fps <n> --width <n> --height <n>'
  );
  process.exit(1);
}

const durationInFrames = parseInt(values.frames);
const fps              = parseInt(values.fps);
const width            = parseInt(values.width);
const height           = parseInt(values.height);

// The GPT-generated file exports `export default function ComponentName()`.
// We generate a tiny Root wrapper that imports it and registers it with Remotion.
// The wrapper is written next to the component file and cleaned up after.
const absCompFile  = resolve(compFile);
const wrapperPath  = `${absCompFile}.root.tsx`;
const escapedPath  = absCompFile.replace(/\\/g, '/');

await writeFile(wrapperPath, `
import React from 'react';
import { Composition, registerRoot } from 'remotion';
import Component from '${escapedPath}';

const Root = () => (
  <Composition
    id="${compId}"
    component={Component}
    durationInFrames={${durationInFrames}}
    fps={${fps}}
    width={${width}}
    height={${height}}
  />
);

registerRoot(Root);
`);

try {
  console.log(`[remotion] bundling ${compFile} (comp=${compId})...`);

  const bundled = await bundle({
    entryPoint: wrapperPath,
    webpackOverride: (config) => config,
  });

  const comp = await selectComposition({
    serveUrl: bundled,
    id: compId,
    inputProps: {},
  });

  await renderMedia({
    composition: {
      ...comp,
      durationInFrames,
      fps,
      width,
      height,
    },
    serveUrl: bundled,
    codec: 'vp8',
    pixelFormat: 'yuva420p',   // RGBA — alpha channel preserved for ffmpeg overlay
    imageFormat: 'png',        // Required for transparent (yuva420p) rendering
    crf: 18,                   // VP8 quality: 0 (best) – 63 (worst), default ~28
    outputLocation: output,
    inputProps: {},
    chromiumOptions: {
      headless: true,
      disableWebSecurity: true,
    },
    onProgress: ({ progress }) => {
      process.stdout.write(`\r[remotion] rendering ${Math.round(progress * 100)}%`);
    },
  });

  console.log(`\n[remotion] done → ${output}`);
} finally {
  await unlink(wrapperPath).catch(() => {});
}
