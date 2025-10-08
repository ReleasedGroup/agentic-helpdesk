import { test, expect } from '@playwright/test';
import { waitForHydration } from '../utils';

test.describe('Notifications', () => {
  test.beforeEach(async ({ page }) => {
    // Ensure logged in
    await page.goto('/login');
    await page.getByLabel('Email').fill('admin@example.com');
    await page.getByLabel('Password').fill('Admin!12345');
    await page.getByRole('button', { name: 'Sign in' }).click();
  });

  test('load notifications for admin', async ({ page }) => {
    await page.goto('/agent/notifications');
    await waitForHydration(page);
    const userBox = page.getByPlaceholder('Search user by email or name');
    await userBox.fill('admin');
    // Prefer selecting explicit admin entry; if not present, proceed to Load safely
    const adminOption = page.getByRole('button', { name: /admin@example\.com/ });
    if (await adminOption.count()) {
      await adminOption.first().click();
    }
    await page.getByRole('button', { name: 'Load' }).click();

    await expect(page.getByText('Notifications')).toBeVisible();
    // Verify page renders even if there are no notifications yet
  });
});
