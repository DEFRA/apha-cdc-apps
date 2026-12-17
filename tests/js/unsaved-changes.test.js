import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest';
import { click } from './helpers/click.js';

const PROFILE_QUESTION = 'Changes made to the profile will not be saved. Do you want to continue?';
const SPECIES_QUESTION = 'Changes made to the species will not be saved. Do you want to continue?';

let navigatedTo;
let listeners = [];

// jsdom does not implement the dialog methods, so give them the part of the behaviour the script relies on.
beforeAll(() => {
  HTMLDialogElement.prototype.showModal = function showModal() {
    this.setAttribute('open', '');
  };
  HTMLDialogElement.prototype.close = function close() {
    this.removeAttribute('open');
  };
});

function page({ marked = true, question = PROFILE_QUESTION, withDialog = true } = {}) {
  document.body.innerHTML = `
    <header><a id="home" href="/Landing/Internal">D2R2 Home</a></header>
    <a id="away" href="/SurveillanceProfiles/Search">Search disease profiles</a>
    <a id="elsewhere" href="https://elsewhere.example/page">Another site</a>
    <a id="jump" href="#main-content">Skip to main content</a>
    <a id="same" href="${window.location.pathname}${window.location.search}">This page</a>
    <a id="new-window" href="/Help" target="_blank">Help</a>
    <a id="download" href="/files/guide.pdf" download>Guide</a>
    <a id="mail" href="mailto:d2r2@example.gov.uk">Email us</a>
    <form id="edit" method="post" ${marked ? `data-app-unsaved-changes="${question}"` : ''}>
      <input type="hidden" name="profileVersionId" value="1" />
      <input type="text" name="title" value="Q Fever" />
      <textarea name="notes">First</textarea>
      <select name="status"><option value="a" selected>A</option><option value="b">B</option></select>
      <input type="checkbox" name="ticked" value="yes" />
      <button type="submit" id="save">Save</button>
    </form>
    ${withDialog ? `
    <dialog class="app-modal" id="unsaved-changes-dialog">
      <p data-unsaved-message></p>
      <button type="button" id="leave" data-unsaved-leave>Leave page</button>
      <button type="button" id="stay" data-unsaved-stay>Stay on page</button>
    </dialog>` : ''}`;
}

async function load() {
  const { origin, pathname, search, href } = window.location;
  let current = href;

  vi.stubGlobal('location', {
    origin,
    pathname,
    search,
    get href() {
      return current;
    },
    set href(value) {
      navigatedTo.push(value);
      current = value;
    }
  });

  vi.resetModules();

  // The script listens on the document, which outlives each test's page, so take its listeners off again afterwards.
  const add = document.addEventListener;

  document.addEventListener = function addEventListener(type, listener, options) {
    listeners.push([type, listener, options]);
    return add.call(this, type, listener, options);
  };
  try {
    await import('../../src/CDC.Web/wwwroot/js/unsaved-changes.js');
  } finally {
    document.addEventListener = add;
  }

  // The script remembers the page once its fields are set up, which is after the load that has already happened.
  await new Promise((resolve) => setTimeout(resolve, 0));
}

const dialog = () => document.getElementById('unsaved-changes-dialog');
const field = (name) => document.querySelector(`[name="${name}"]`);

function change(name, value) {
  field(name).value = value;
}

describe('unsaved-changes', () => {
  beforeEach(() => {
    navigatedTo = [];
  });

  afterEach(() => {
    listeners.forEach(([type, listener, options]) => document.removeEventListener(type, listener, options));
    listeners = [];
    vi.unstubAllGlobals();
    document.body.innerHTML = '';
  });

  it('lets a link go straight away when nothing on the page was changed', async () => {
    page();
    await load();

    expect(click(document.getElementById('home'))).toBe(false);
    expect(dialog().hasAttribute('open')).toBe(false);
  });

  it('asks first when a field was changed, with the question the form carries', async () => {
    page();
    await load();
    change('title', 'Q Fever (revised)');

    expect(click(document.getElementById('home'))).toBe(true);
    expect(dialog().hasAttribute('open')).toBe(true);
    expect(dialog().querySelector('[data-unsaved-message]').textContent).toBe(PROFILE_QUESTION);
    expect(navigatedTo).toEqual([]);
  });

  it('asks the question the form carries, so a species page can word it for itself', async () => {
    page({ question: SPECIES_QUESTION });
    await load();
    change('notes', 'Second');

    click(document.getElementById('home'));

    expect(dialog().querySelector('[data-unsaved-message]').textContent).toBe(SPECIES_QUESTION);
  });

  it.each([
    ['a text box', () => change('title', 'Other')],
    ['a text area', () => change('notes', 'Second')],
    ['a drop-down', () => change('status', 'b')],
    ['a tick box', () => { field('ticked').checked = true; }],
    ['a field added by script, as a new row is', () => {
      const added = document.createElement('input');
      added.name = 'row[3]';
      added.value = 'new';
      document.getElementById('edit').append(added);
    }]
  ])('counts a change to %s', async (_, edit) => {
    page();
    await load();
    edit();

    expect(click(document.getElementById('away'))).toBe(true);
  });

  it('does not ask when a change was put back as it was', async () => {
    page();
    await load();
    change('title', 'Other');
    change('title', 'Q Fever');

    expect(click(document.getElementById('home'))).toBe(false);
  });

  it('asks first when an answer panel holds a change its OK has not written to the form yet', async () => {
    page();
    await load();
    document.getElementById('edit').addEventListener('app:pending-changes', (event) => event.preventDefault());

    expect(click(document.getElementById('home'))).toBe(true);
    expect(dialog().hasAttribute('open')).toBe(true);
    expect(dialog().querySelector('[data-unsaved-message]').textContent).toBe(PROFILE_QUESTION);
    expect(navigatedTo).toEqual([]);
  });

  it('lets a link go when an answer panel is asked and holds no change', async () => {
    page();
    await load();
    const asked = vi.fn();
    document.getElementById('edit').addEventListener('app:pending-changes', asked);

    expect(click(document.getElementById('home'))).toBe(false);
    expect(asked).toHaveBeenCalledTimes(1);
  });

  it('stays on the page, and asks again for the next link, when the user chooses to stay', async () => {
    page();
    await load();
    change('title', 'Other');
    click(document.getElementById('home'));

    document.getElementById('stay').click();

    expect(dialog().hasAttribute('open')).toBe(false);
    expect(navigatedTo).toEqual([]);
    expect(field('title').value).toBe('Other');
    expect(click(document.getElementById('away'))).toBe(true);
    expect(dialog().hasAttribute('open')).toBe(true);
  });

  it('goes to the link that was followed when the user chooses to leave', async () => {
    page();
    await load();
    change('title', 'Other');
    click(document.getElementById('away'));

    document.getElementById('leave').click();

    expect(dialog().hasAttribute('open')).toBe(false);
    expect(navigatedTo).toEqual([document.getElementById('away').href]);
  });

  it('forgets the link when the dialog is dismissed with Escape, so a stray leave goes nowhere', async () => {
    page();
    await load();
    change('title', 'Other');
    click(document.getElementById('away'));

    dialog().dispatchEvent(new Event('cancel'));
    dialog().removeAttribute('open');
    document.getElementById('leave').click();

    expect(navigatedTo).toEqual([]);
  });

  it.each([
    ['one that jumps within the page', 'jump', {}],
    ['one to this same page', 'same', {}],
    ['one that opens a new window', 'new-window', {}],
    ['one that downloads a file', 'download', {}],
    ['an email link', 'mail', {}],
    ['a click with the control key down, which opens a new tab', 'away', { ctrlKey: true }],
    ['a click with the shift key down, which opens a new window', 'away', { shiftKey: true }],
    ['a click with the middle button', 'away', { button: 1 }]
  ])('does not hold back %s, even with changes', async (_, id, init) => {
    page();
    await load();
    change('title', 'Other');

    expect(click(document.getElementById(id), init)).toBe(false);
    expect(dialog().hasAttribute('open')).toBe(false);
  });

  it('holds back a link to another site, as it leaves the page too', async () => {
    page();
    await load();
    change('title', 'Other');

    expect(click(document.getElementById('elsewhere'))).toBe(true);
  });

  it('leaves a link alone when another script has already taken the click over', async () => {
    page();
    await load();
    change('title', 'Other');
    document.getElementById('away').addEventListener('click', (event) => event.preventDefault());

    click(document.getElementById('away'));

    expect(dialog().hasAttribute('open')).toBe(false);
  });

  it('does not stand in the way of saving the form', async () => {
    page();
    await load();
    change('title', 'Other');
    let prevented;

    document.getElementById('edit').addEventListener('submit', (event) => {
      prevented = event.defaultPrevented;
      event.preventDefault();
    });
    document.getElementById('save').click();

    expect(prevented).toBe(false);
    expect(dialog().hasAttribute('open')).toBe(false);
  });

  it('does nothing on a page with no form marked for it', async () => {
    page({ marked: false });
    await load();
    change('title', 'Other');

    expect(click(document.getElementById('home'))).toBe(false);
  });

  it('does nothing on a page without the dialog', async () => {
    page({ withDialog: false });
    await load();
    change('title', 'Other');

    expect(click(document.getElementById('home'))).toBe(false);
  });
});
