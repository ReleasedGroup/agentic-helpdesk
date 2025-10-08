import { test, expect } from '@playwright/test';
import { waitForHydration } from '../utils';

test.describe('Knowledge Base', () => {
  test.beforeEach(async ({ page }) => {
    // Ensure logged in
    await page.goto('/login');
    await page.getByLabel('Email').fill('admin@example.com');
    await page.getByLabel('Password').fill('Admin!12345');
    await page.getByRole('button', { name: 'Sign in' }).click();
  });

  test('create new article and verify list', async ({ page }) => {
    await page.goto('/agent/kb');
    await waitForHydration(page);
    await page.getByRole('link', { name: 'New Article' }).click();
    await waitForHydration(page);

    await page.getByLabel('Title').fill('Test Article');
    await page.getByLabel('Content').fill('This is a test article.');
    await page.getByLabel('Category (optional)').fill('General');
    await page.getByLabel('Published').check();
    await page.getByRole('button', { name: 'Save' }).click();

    await expect(page).toHaveURL(/\/agent\/kb/);
    await waitForHydration(page);
    // Page auto-loads global articles; ensure our article appears
    await expect(page.getByText('Test Article')).toBeVisible({ timeout: 20000 });
  });
});
