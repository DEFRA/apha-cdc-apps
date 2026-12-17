import { beforeAll, beforeEach, describe, expect, it } from 'vitest';

const OPEN_CLASS = 'app-header__menu-panel--open';

function buildHeader() {
  document.body.innerHTML = `
    <nav aria-label="Menu">
      <button type="button" id="app-menu-toggle" aria-controls="app-menu-panel" aria-expanded="false" hidden>Menu</button>
      <div id="app-menu-panel"><a id="first-link" href="#top">Search disease profiles</a></div>
    </nav>
    <p id="elsewhere">Elsewhere</p>
  `;
  // The script starts on DOMContentLoaded, which has already happened in the test page.
  document.dispatchEvent(new Event('DOMContentLoaded'));
}

const toggle = () => document.getElementById('app-menu-toggle');
const panel = () => document.getElementById('app-menu-panel');

describe('header menu script', () => {
  beforeAll(async () => {
    await import('../../src/CDC.Web/wwwroot/js/header-menu.js');
  });

  beforeEach(() => {
    buildHeader();
  });

  it('shows the Menu button and collapses the panel once it runs, since both are left alone without JavaScript', () => {
    expect(toggle().hidden).toBe(false);
    expect(toggle().getAttribute('aria-expanded')).toBe('false');
    expect(panel().classList.contains(OPEN_CLASS)).toBe(false);
  });

  it('opens and closes the panel from the Menu button', () => {
    toggle().click();

    expect(toggle().getAttribute('aria-expanded')).toBe('true');
    expect(panel().classList.contains(OPEN_CLASS)).toBe(true);

    toggle().click();

    expect(toggle().getAttribute('aria-expanded')).toBe('false');
    expect(panel().classList.contains(OPEN_CLASS)).toBe(false);
  });

  it('keeps the panel open when a link inside it is clicked, but closes it for a click elsewhere', () => {
    toggle().click();
    document.getElementById('first-link').dispatchEvent(new MouseEvent('click', { bubbles: true, cancelable: true }));

    expect(panel().classList.contains(OPEN_CLASS)).toBe(true);

    document.getElementById('elsewhere').click();

    expect(panel().classList.contains(OPEN_CLASS)).toBe(false);
  });

  it('closes the panel on Escape and returns focus to the Menu button', () => {
    toggle().click();
    document.getElementById('first-link').focus();

    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));

    expect(panel().classList.contains(OPEN_CLASS)).toBe(false);
    expect(document.activeElement).toBe(toggle());
  });
});
