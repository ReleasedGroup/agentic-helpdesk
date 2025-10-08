import { test, expect } from '@playwright/test';

test.describe('Login', () => {
  test('can login with default admin', async ({ page }) => {
    await page.goto('/login');
    await page.getByLabel('Email').fill('admin@example.com');
    await page.getByLabel('Password').fill('Admin!12345');
    await page.getByRole('button', { name: 'Sign in' }).click();

    // Redirect lands on /; ensure Logout link is visible (authorized)
    await page.goto('/');
    await expect(page.getByRole('button', { name: 'Logout' })).toBeVisible();
  });
});

