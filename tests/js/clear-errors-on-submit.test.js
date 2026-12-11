import { beforeAll, beforeEach, describe, expect, it } from 'vitest';

function buildPage() {
  document.title = 'Error: Review timings - D2R2';
  document.body.innerHTML = `
    <div class="govuk-error-summary"><h2>There is a problem</h2></div>
    <form id="clearing" data-app-clear-errors-on-submit>
      <div class="govuk-form-group govuk-form-group--error" id="from-group">
        <p id="FromDate-error" class="govuk-error-message">Enter a from date</p>
        <input id="FromDate" class="govuk-input govuk-input--error" aria-describedby="FromDate-hint FromDate-error">
      </div>
      <div class="govuk-form-group govuk-form-group--error">
        <p id="AuthorId-error" class="govuk-error-message">Select an author</p>
        <select id="AuthorId" class="govuk-select govuk-select--error" aria-describedby="AuthorId-error"></select>
      </div>
      <button type="submit" id="generate">Generate</button>
    </form>
    <form id="other">
      <p class="govuk-error-message" id="other-error">Left alone</p>
      <button type="submit" id="other-submit">Go</button>
    </form>
  `;
}

function submit(formId) {
  const form = document.getElementById(formId);
  const event = new SubmitEvent('submit', { submitter: form.querySelector('button'), bubbles: true, cancelable: true });
  form.dispatchEvent(event);

  return event;
}

describe('clear errors on submit', () => {
  beforeAll(async () => {
    await import('../../src/CDC.Web/wwwroot/js/clear-errors-on-submit.js');
  });

  beforeEach(buildPage);

  it('removes the error summary, the messages and the error styling when the form is submitted', () => {
    submit('clearing');

    expect(document.querySelector('.govuk-error-summary')).toBeNull();
    expect(document.querySelectorAll('#clearing .govuk-error-message')).toHaveLength(0);
    expect(document.querySelectorAll('#clearing .govuk-form-group--error')).toHaveLength(0);
    expect(document.getElementById('FromDate').classList.contains('govuk-input--error')).toBe(false);
    expect(document.getElementById('AuthorId').classList.contains('govuk-select--error')).toBe(false);
  });

  it('stops describing the fields by their error messages, but keeps their hints', () => {
    submit('clearing');

    expect(document.getElementById('FromDate').getAttribute('aria-describedby')).toBe('FromDate-hint');
    expect(document.getElementById('AuthorId').hasAttribute('aria-describedby')).toBe(false);
  });

  it('takes the "Error:" prefix off the page title', () => {
    submit('clearing');

    expect(document.title).toBe('Review timings - D2R2');
  });

  it('does not stop the form from being submitted', () => {
    expect(submit('clearing').defaultPrevented).toBe(false);
  });

  it('leaves a form that did not ask for it alone', () => {
    submit('other');

    expect(document.getElementById('other-error')).not.toBeNull();
    expect(document.querySelector('.govuk-error-summary')).not.toBeNull();
    expect(document.title).toBe('Error: Review timings - D2R2');
  });
});
