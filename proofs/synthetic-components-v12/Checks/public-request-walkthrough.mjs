// DOM-driven local fictional field selection; no submission or network action.
export const chooseFictionalRequest = `(() => {
  const values = { Treatment: 'exam-demo', PreferredDate: '2026-12-27', Contact: '0000000000', OnBehalf: 'self' };
  for (const [id, value] of Object.entries(values)) {
    const field = document.getElementById(id);
    if (!field || field.disabled || (field.tagName === 'SELECT' && ![...field.options].some(option => option.value === value))) return false;
    field.value = value;
    field.dispatchEvent(new Event('input', { bubbles: true }));
    field.dispatchEvent(new Event('change', { bubbles: true }));
  }
  return Object.entries(values).every(([id, value]) => document.getElementById(id).value === value && document.getElementById(id).validity.valid);
})()`;

export const requestStillDisabled = "document.querySelector('.request-form button[type=submit]')?.disabled===true && document.querySelector('.form-note')?.textContent.includes('Example requests are not saved')";
export const privacyReached = "location.pathname==='/Privacy' && document.readyState==='complete' && document.querySelector('main h1')?.textContent.trim()==='Privacy in this preview'";
