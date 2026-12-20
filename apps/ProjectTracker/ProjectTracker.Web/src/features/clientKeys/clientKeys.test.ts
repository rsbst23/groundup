import { describe, expect, it } from 'vitest';
import type { ClientKeyDto, ClientKeysOverviewDto } from '../../api/clientKeys';
import { ClientKeyOrigin, ClientKeyPurpose, ClientKeyStatus } from '../../api/labels';
import { clientCheck, dayOf, inUseFirst, keyNote, keysNeedingReplacement, looksLikePem, newTestKeyPem, statusColor, toPem } from './clientKeys';

function key(overrides: Partial<ClientKeyDto> = {}): ClientKeyDto {
  return {
    kid: 'kid-1',
    purpose: ClientKeyPurpose.KeycloakClients,
    provider: 'database',
    algorithm: 'ES256',
    status: ClientKeyStatus.Active,
    origin: ClientKeyOrigin.Generated,
    createdAt: '2026-12-01T10:00:00Z',
    activatedAt: '2026-12-01T10:00:00Z',
    retiringAt: null,
    retiredAt: null,
    rotationDueAt: '2027-03-01T10:00:00Z',
    needsReplacement: false,
    privateKeyErased: false,
    publicJwk: { kty: 'EC', kid: 'kid-1', alg: 'ES256', crv: 'P-256', x: 'x', y: 'y' },
    ...overrides,
  };
}

function overview(overrides: Partial<ClientKeysOverviewDto> = {}): ClientKeysOverviewDto {
  return { keys: [key()], rotationInProgress: false, lastVerifiedAt: null, targetsBehind: null, warningDays: 14, ...overrides };
}

const time = (iso: string) => `at ${iso}`;

describe('keyNote', () => {
  it('says when a generated key rotates itself', () => {
    expect(keyNote(key())).toBe('Rotates automatically on 2027-03-01.');
  });

  it('tells a person what to do with an imported key near its date', () => {
    expect(keyNote(key({ origin: ClientKeyOrigin.Imported }))).toBe('Imported: not rotated automatically. Due 2027-03-01.');
    expect(keyNote(key({ origin: ClientKeyOrigin.Imported, needsReplacement: true }))).toContain('import its replacement');
  });

  it('sends the provisioning key to the repair', () => {
    const provisioning = key({ purpose: ClientKeyPurpose.Provisioning });
    expect(keyNote(provisioning)).toBe('Replaced with Repair with Keycloak admin; due 2027-03-01.');
    expect(keyNote({ ...provisioning, needsReplacement: true })).toBe(
      'Due 2027-03-01: use Repair with Keycloak admin and give the provisioning client a new key.',
    );
  });

  it('explains New, Retiring and Retired', () => {
    expect(keyNote(key({ status: ClientKeyStatus.New }))).toContain('starts signing once all of them have it');
    expect(keyNote(key({ status: ClientKeyStatus.Retiring }))).toContain('still published for sign-ins in flight');
    expect(keyNote(key({ status: ClientKeyStatus.Retired }))).toBe('Removed from every client.');
  });

  it('says an erased provisioning key stays on its client until the next repair (G10)', () => {
    const erased = key({ purpose: ClientKeyPurpose.Provisioning, status: ClientKeyStatus.Retiring, privateKeyErased: true });
    expect(keyNote(erased)).toContain('until the next Repair with Keycloak admin');
  });
});

describe('clientCheck', () => {
  it('before any check', () => {
    expect(clientCheck(overview(), time)).toEqual({ text: expect.stringContaining('not been checked yet'), warning: false });
  });

  it('every client in step', () => {
    expect(clientCheck(overview({ lastVerifiedAt: '2026-12-02T00:00:00Z', targetsBehind: 0 }), time)).toEqual({
      text: 'Every client carried the current keys at the last check (at 2026-12-02T00:00:00Z).',
      warning: false,
    });
  });

  it('clients behind: a warning with the way out', () => {
    const one = clientCheck(overview({ lastVerifiedAt: '2026-12-02T00:00:00Z', targetsBehind: 1 }), time);
    expect(one.warning).toBe(true);
    expect(one.text).toMatch(/^1 client did not/);
    expect(one.text).toContain('Repair with Keycloak admin');
    expect(clientCheck(overview({ lastVerifiedAt: '2026-12-02T00:00:00Z', targetsBehind: 3 }), time).text).toMatch(/^3 clients did not/);
  });
});

describe('the list', () => {
  it('shows the keys in use before the Retired ones, keeping their order', () => {
    const keys = [
      key({ kid: 'a', status: ClientKeyStatus.Retired }),
      key({ kid: 'b', status: ClientKeyStatus.Active }),
      key({ kid: 'c', status: ClientKeyStatus.Retired }),
      key({ kid: 'd', status: ClientKeyStatus.Retiring }),
    ];
    expect(inUseFirst(keys).map((k) => k.kid)).toEqual(['b', 'd', 'a', 'c']);
  });

  it('colours each status', () => {
    expect([0, 1, 2, 3].map(statusColor)).toEqual(['info', 'success', 'warning', 'default']);
  });

  it('finds the keys that need replacing', () => {
    expect(keysNeedingReplacement(overview({ keys: [key({ kid: 'a' }), key({ kid: 'b', needsReplacement: true })] })).map((k) => k.kid)).toEqual(['b']);
  });

  it('reads the day of a date', () => {
    expect(dayOf('2027-03-01T10:00:00Z')).toBe('2027-03-01');
  });
});

describe('the development test key', () => {
  it('is a P-256 private key in PKCS#8 PEM that the page accepts', async () => {
    const pem = await newTestKeyPem();
    expect(looksLikePem(pem)).toBe(true);
    expect(pem).toMatch(/^-----BEGIN PRIVATE KEY-----\n/);
    expect(pem.split('\n').slice(1, -1).every((line) => line.length <= 64)).toBe(true);
    const der = Uint8Array.from(atob(pem.split('\n').slice(1, -1).join('')), (c) => c.charCodeAt(0));
    await expect(crypto.subtle.importKey('pkcs8', der, { name: 'ECDSA', namedCurve: 'P-256' }, false, ['sign'])).resolves.toBeDefined();
  });

  it('is new each time', async () => {
    expect(await newTestKeyPem()).not.toBe(await newTestKeyPem());
  });

  it('wraps base64 at 64 characters', () => {
    expect(toPem('TEST', new Uint8Array(60).buffer).split('\n')).toEqual([
      '-----BEGIN TEST-----',
      'A'.repeat(64),
      'A'.repeat(16),
      '-----END TEST-----',
    ]);
  });
});

describe('looksLikePem', () => {
  it('accepts one PEM block, with surrounding blank space', () => {
    expect(looksLikePem('\n-----BEGIN PRIVATE KEY-----\nMIGH\n-----END PRIVATE KEY-----\n')).toBe(true);
  });

  it('refuses anything else (the API says why for a wrong kind of block)', () => {
    expect(looksLikePem('')).toBe(false);
    expect(looksLikePem('MIGHAgEAMBMGByqGSM49')).toBe(false);
    expect(looksLikePem('-----BEGIN PRIVATE KEY-----')).toBe(false);
  });
});
