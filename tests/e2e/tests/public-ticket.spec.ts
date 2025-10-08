import { test, expect } from '@playwright/test';
import { waitForHydration } from '../utils';

test.describe('New Ticket Page', () => {
  test('submit a public ticket shows success', async ({ page }) => {
    await page.goto('/public/ticket');
    await waitForHydration(page);

    await page.getByLabel('Your Email Address').fill('nick@releasedgroup.com');
    await page.getByLabel('Title').fill('Test Ticket');
    // Description editor is a textarea within MarkdownEditor; target contenteditable or textarea by placeholder
    const desc = page.getByPlaceholder('Describe the issue');
    await desc.click();
    await desc.fill('This is a test ticket.');

    await page.getByRole('button', { name: 'Submit Ticket' }).click();

    await expect(page.getByText('Ticket created')).toBeVisible();
    await expect(page.getByText('Test Ticket')).toBeVisible();
  });
});
