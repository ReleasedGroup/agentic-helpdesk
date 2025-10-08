import { test, expect } from '@playwright/test';
import { waitForHydration } from '../utils';

test.describe('Users admin', () => {
  test.beforeEach(async ({ page }) => {
    // Ensure logged in
    await page.goto('/login');
    await page.getByLabel('Email').fill('admin@example.com');
    await page.getByLabel('Password').fill('Admin!12345');
    await page.getByRole('button', { name: 'Sign in' }).click();
  });

  test('invite, disable/enable, reset, and delete a user', async ({ page }) => {
    const uniqueEmail = `nick+${Date.now()}@releasedgroup.com`;
    await page.goto('/admin/users');
    await waitForHydration(page);

    // Invite
    await page.getByLabel('Email').fill(uniqueEmail);
    // Disambiguate invite checkboxes by ID to avoid strict mode conflicts
    await page.locator('#roleAgent').check();
    await page.locator('#roleAdmin').check();
    await page.getByRole('button', { name: 'Invite' }).click();

    // Temporary password dialog appears; close it
    await expect(page.getByText('User invited')).toBeVisible();
    await page.getByRole('button', { name: 'Close' }).click();

    // Ensure user appears in list
    await expect(page.getByText(uniqueEmail)).toBeVisible();

    // Disable
    await page.getByRole('button', { name: 'Disable' }).first().click();
    await page.getByRole('button', { name: 'Confirm' }).click();
    // Enabled/disabled indicators appear as actions; we just ensure the row still present
    await expect(page.getByRole('row', { name: /nick@releasedgroup\.com/ })).toBeVisible();

    // Enable
    await page.getByRole('button', { name: 'Enable' }).first().click();
    await page.getByRole('button', { name: 'Confirm' }).click();

    // Reset password (set password)
    await page.getByRole('button', { name: 'Set password' }).first().click();
    await page.getByRole('button', { name: 'Confirm' }).click();

    // Delete user
    await page.getByRole('button', { name: 'Delete' }).first().click();
    await page.getByRole('button', { name: 'Confirm' }).click();
    await expect(page.getByText(uniqueEmail)).toHaveCount(0);
  });
});
