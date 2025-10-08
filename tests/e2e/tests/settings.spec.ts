import { test, expect } from '@playwright/test';
import { waitForHydration } from '../utils';

test.describe('Settings', () => {
  test.beforeEach(async ({ page }) => {
    // Ensure logged in
    await page.goto('/login');
    await page.getByLabel('Email').fill('admin@example.com');
    await page.getByLabel('Password').fill('Admin!12345');
    await page.getByRole('button', { name: 'Sign in' }).click();
  });

  test('add and persist a setting', async ({ page }) => {
    await page.goto('/admin/settings');
    await waitForHydration(page);

    // Create setting
    await page.getByRole('button', { name: 'Refresh' }).click();
    await page.getByLabel('Key').fill('TestKey');
    await page.getByLabel('Value').fill('TestValue');
    await page.getByRole('button', { name: 'Save' }).click();

    // After save Load is called, list shows item
    await expect(page.getByRole('cell', { name: 'TestKey' })).toBeVisible();

    // Refresh and ensure still present
    await page.getByRole('button', { name: 'Refresh' }).click();
    await expect(page.getByRole('cell', { name: 'TestKey' })).toBeVisible();
  });
});
