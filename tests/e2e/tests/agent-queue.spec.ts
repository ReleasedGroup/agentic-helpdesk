import { test, expect } from '@playwright/test';
import { waitForHydration } from '../utils';

test.describe('Agent Queue', () => {
  test.beforeEach(async ({ page }) => {
    // Ensure logged in
    await page.goto('/login');
    await page.getByLabel('Email').fill('admin@example.com');
    await page.getByLabel('Password').fill('Admin!12345');
    await page.getByRole('button', { name: 'Sign in' }).click();
  });

  test('work a ticket end-to-end', async ({ page }) => {
    await page.goto('/agent/queue');
    await waitForHydration(page);

    // Select customer: type 'rel' and click releasedgroup.com
    const customer = page.getByPlaceholder('Search customer by name or domain');
    await customer.fill('rel');
    await page.getByRole('button', { name: /releasedgroup\.com/ }).click();

    // Click top ticket
    const firstLink = page.locator('tbody tr').first().getByRole('link');
    await firstLink.click();
    await waitForHydration(page);

    // Change Status and save
    const currentStatus = await page.locator('#statusSelect').inputValue();
    const newStatus = currentStatus === 'Open' ? 'Pending' : 'Open';
    await page.locator('#statusSelect').selectOption(newStatus);
    await page.getByRole('button', { name: 'Save' }).first().click();

    // Change Priority and save (second Save button in header area)
    const currentPriority = await page.locator('#prioritySelect').inputValue();
    const newPriority = currentPriority === 'Urgent' ? 'High' : 'Urgent';
    await page.locator('#prioritySelect').selectOption(newPriority);
    await page.getByRole('button', { name: 'Save' }).nth(1).click();

    // Assign to admin@example.com
    const assign = page.getByPlaceholder('Search user by email or name');
    await assign.fill('ad');
    await page.getByRole('button', { name: /admin@example\.com/ }).click();
    await page.getByRole('button', { name: 'Assign' }).click();

    // Assigned To card shows email (not GUID)
    await expect(page.getByText('Assigned To').locator('xpath=..')).toContainText('admin@example.com');

    // Add a message
    await page.getByPlaceholder('Write a message').fill('Automated test message');
    await page.getByRole('button', { name: 'Post Message' }).click();
    await expect(page.getByText('Automated test message')).toBeVisible();
  });
});
