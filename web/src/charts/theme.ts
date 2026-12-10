// Shared chart chrome: recessive axes and grid so the data marks carry the color.
export const AXIS_TICK = { fill: '#5c6470', fontSize: 12 };
export const GRID_STROKE = '#e7e7e7';
export const BASELINE_STROKE = '#c2c2c2';

/** Chart entry animation, off for users who ask the OS for reduced motion (and in jsdom). */
export const ANIMATE =
  typeof window !== 'undefined' &&
  typeof window.matchMedia === 'function' &&
  !window.matchMedia('(prefers-reduced-motion: reduce)').matches;
