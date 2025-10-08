import { Page } from '@playwright/test';

// Wait for Blazor Server to hydrate after navigation.
// Heuristic: wait for initializers json and a short debounce.
export async function waitForHydration(page: Page) {
  try {
    await page.waitForLoadState('domcontentloaded');
  } catch {}
  try {
    await page.waitForResponse(r => r.url().includes('/_blazor/initializers'), { timeout: 10000 });
  } catch {}
  // Small delay to allow the circuit to attach and handlers to wire.
  await page.waitForTimeout(150);
}

