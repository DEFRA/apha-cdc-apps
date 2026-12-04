import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

let scrolled;

function page({ errorSummary = false, hiddenErrorSummary = false, marked = true, heading = '<h2 id="heading">Add global user</h2>' } = {}) {
  document.body.innerHTML = `
    ${errorSummary ? '<div class="govuk-error-summary" tabindex="-1" id="summary">There is a problem</div>' : ''}
    ${hiddenErrorSummary ? '<div class="govuk-error-summary" hidden>The references dialog\'s own, hidden summary</div>' : ''}
    <button id="add">Add</button>
    <form id="global-user-panel" ${marked ? 'data-app-focus-panel' : ''}>
      ${heading}
      <input id="UserName" />
    </form>`;
}

async function load(hash) {
  window.history.replaceState({}, '', `/UserAdmin/GlobalUsers${hash}`);
  vi.resetModules();
  await import('../../src/CDC.Web/wwwroot/js/panel-focus.js');
}

describe('panel-focus', () => {
  beforeEach(() => {
    scrolled = [];
    Element.prototype.scrollIntoView = function scrollIntoView(options) {
      scrolled.push({ id: this.id, options });
    };
  });

  afterEach(() => {
    document.body.innerHTML = '';
    window.history.replaceState({}, '', '/');
  });

  it('scrolls the opened panel into view and moves focus to its heading', async () => {
    page();

    await load('#global-user-panel');

    expect(scrolled).toEqual([{ id: 'global-user-panel', options: { block: 'start' } }]);
    expect(document.activeElement).toBe(document.getElementById('heading'));
    expect(document.getElementById('heading').getAttribute('tabindex')).toBe('-1');
  });

  it('uses the first h3 when the panel has no h2', async () => {
    page({ heading: '<h3 id="heading">Profile section permissions</h3>' });

    await load('#global-user-panel');

    expect(document.activeElement).toBe(document.getElementById('heading'));
  });

  it('focuses the panel itself when it has no heading', async () => {
    page({ heading: '' });

    await load('#global-user-panel');

    expect(document.activeElement).toBe(document.getElementById('global-user-panel'));
  });

  it('keeps a tabindex the heading already has', async () => {
    page({ heading: '<h2 id="heading" tabindex="0">Add global user</h2>' });

    await load('#global-user-panel');

    expect(document.getElementById('heading').getAttribute('tabindex')).toBe('0');
  });

  it('leaves focus on an error summary, which has to keep it', async () => {
    page({ errorSummary: true });
    document.getElementById('summary').focus();

    await load('#global-user-panel');

    expect(document.activeElement).toBe(document.getElementById('summary'));
    expect(scrolled).toEqual([]);
  });

  it('is not stopped by an error summary that is hidden', async () => {
    page({ hiddenErrorSummary: true });

    await load('#global-user-panel');

    expect(document.activeElement).toBe(document.getElementById('heading'));
  });

  it('does nothing when the address names no panel', async () => {
    page();
    document.getElementById('add').focus();

    await load('');

    expect(document.activeElement).toBe(document.getElementById('add'));
    expect(scrolled).toEqual([]);
  });

  it('does nothing when the address names something that is not a marked panel', async () => {
    page({ marked: false });

    await load('#global-user-panel');

    expect(scrolled).toEqual([]);
    expect(document.activeElement).toBe(document.body);
  });

  it('does nothing when no element has the id in the address', async () => {
    page();

    await load('#not-on-the-page');

    expect(scrolled).toEqual([]);
  });

  it('does nothing when the address cannot be decoded', async () => {
    page();

    await load('#%E0%A4%A');

    expect(scrolled).toEqual([]);
  });

  it('waits for the page to be parsed when it runs earlier', async () => {
    page();
    Object.defineProperty(document, 'readyState', { value: 'loading', configurable: true });

    await load('#global-user-panel');

    expect(scrolled).toEqual([]);

    Object.defineProperty(document, 'readyState', { value: 'complete', configurable: true });
    document.dispatchEvent(new Event('DOMContentLoaded'));

    expect(document.activeElement).toBe(document.getElementById('heading'));
    expect(scrolled).toHaveLength(1);
  });
});
