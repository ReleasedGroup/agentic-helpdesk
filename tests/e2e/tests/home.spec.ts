import { test, expect } from '@playwright/test';

test.describe('Home Page', () => {
  test('Home Page Loads and primary links work', async ({ page }) => {
    await page.goto('/');
    await expect(page.getByRole('heading', { name: 'AI Helpdesk for MSPs' })).toBeVisible();

    // Get Started navigates to /public/ticket
    await page.getByRole('link', { name: 'Get Started' }).click();
    await expect(page).toHaveURL(/\/public\/ticket$/);

    // Back to home and Browse Knowledge Base -> /public/kb
    await page.goto('/');
    await page.getByRole('link', { name: 'Browse Knowledge Base' }).click();
    await expect(page).toHaveURL(/\/public\/kb$/);
  });
});

