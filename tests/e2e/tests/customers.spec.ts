import { test, expect } from '@playwright/test';
import { waitForHydration } from '../utils';

test.describe('Customers admin', () => {
  test.beforeEach(async ({ page }) => {
    // Ensure logged in
    await page.goto('/login');
    await page.getByLabel('Email').fill('admin@example.com');
    await page.getByLabel('Password').fill('Admin!12345');
    await page.getByRole('button', { name: 'Sign in' }).click();
  });

  test('create customer, add domain, and delete', async ({ page }) => {
    const uniqueName = `Test Company ${Date.now()}`;
    const uniqueDomain = `test${Date.now()}.com`;
    await page.goto('/admin/customers');
    await waitForHydration(page);

    // Create customer
    await page.getByLabel('Name').fill(uniqueName);
    await page.getByRole('button', { name: 'Create' }).click();
    await expect(page.getByRole('row', { name: new RegExp(uniqueName) })).toBeVisible();

    // Add domain to the new customer (assume first row is newest)
    const firstRow = page.locator('tbody tr').first();
    await firstRow.getByPlaceholder('example.com').fill(uniqueDomain);
    await firstRow.getByRole('button', { name: 'Add' }).click();
    await expect(firstRow.getByText(uniqueDomain)).toBeVisible();

    // Delete customer
    await firstRow.getByRole('button', { name: 'Delete' }).click();
    await expect(page.getByText(uniqueName)).toHaveCount(0);
  });
});
