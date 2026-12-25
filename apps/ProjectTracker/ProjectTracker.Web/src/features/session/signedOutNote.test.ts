import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { noteSignedOut, SIGNED_OUT_KEY, signedOutLanding, takeSignedOutNote } from './signedOutNote';

function memoryStorage(): Storage {
  const values = new Map<string, string>();
  return {
    get length() {
      return values.size;
    },
    clear: () => values.clear(),
    getItem: (key) => values.get(key) ?? null,
    key: (index) => [...values.keys()][index] ?? null,
    removeItem: (key) => void values.delete(key),
    setItem: (key, value) => void values.set(key, value),
  };
}

let storage: Storage;
beforeEach(() => {
  storage = memoryStorage();
  vi.stubGlobal('window', { sessionStorage: storage });
});
afterEach(() => vi.unstubAllGlobals());

describe('the signed-out note', () => {
  it('is there once after a sign-out', () => {
    noteSignedOut();

    expect(storage.getItem(SIGNED_OUT_KEY)).toBe('1');
    expect(takeSignedOutNote()).toBe(true);
    expect(takeSignedOutNote()).toBe(false);
    expect(storage.getItem(SIGNED_OUT_KEY)).toBeNull();
  });

  it('is not there without a sign-out', () => {
    expect(takeSignedOutNote()).toBe(false);
  });

  it('ignores a value it did not write', () => {
    storage.setItem(SIGNED_OUT_KEY, 'yes');

    expect(takeSignedOutNote()).toBe(false);
    expect(storage.getItem(SIGNED_OUT_KEY)).toBeNull();
  });

  it('does nothing when the browser keeps nothing', () => {
    const refusing = memoryStorage();
    refusing.setItem = () => {
      throw new Error('QuotaExceededError');
    };
    refusing.getItem = () => {
      throw new Error('SecurityError');
    };
    vi.stubGlobal('window', { sessionStorage: refusing });

    expect(() => noteSignedOut()).not.toThrow();
    expect(takeSignedOutNote()).toBe(false);
  });
});

describe('signedOutLanding', () => {
  it('shows You are signed out. right after a sign-out', () => {
    expect(signedOutLanding(true)).toBe('/sign-in?signedOut=true');
  });

  it('goes straight to the sign-in otherwise, back to the root', () => {
    expect(signedOutLanding(false)).toBe('/sign-in?next=%2F&go=true');
  });
});
