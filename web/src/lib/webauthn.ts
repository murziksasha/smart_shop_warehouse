/** Wave 33: browser helpers for WebAuthn ceremonies */

function b64urlToBuf(b64url: string): ArrayBuffer {
  const pad = '='.repeat((4 - (b64url.length % 4)) % 4)
  const b64 = (b64url + pad).replace(/-/g, '+').replace(/_/g, '/')
  const str = atob(b64)
  const buf = new Uint8Array(str.length)
  for (let i = 0; i < str.length; i++) buf[i] = str.charCodeAt(i)
  return buf.buffer
}

function bufToB64url(buf: ArrayBuffer): string {
  const bytes = new Uint8Array(buf)
  let s = ''
  for (let i = 0; i < bytes.length; i++) s += String.fromCharCode(bytes[i])
  return btoa(s).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '')
}

/** Convert Fido2 JSON options → PublicKeyCredentialCreationOptions */
export function toCreationOptions(options: any): PublicKeyCredentialCreationOptions {
  const o = options.options || options
  return {
    challenge: b64urlToBuf(o.challenge),
    rp: o.rp,
    user: {
      id: b64urlToBuf(o.user.id),
      name: o.user.name,
      displayName: o.user.displayName,
    },
    pubKeyCredParams: o.pubKeyCredParams || o.pubKeyCredParams,
    timeout: o.timeout,
    attestation: o.attestation,
    authenticatorSelection: o.authenticatorSelection,
    excludeCredentials: (o.excludeCredentials || []).map((c: any) => ({
      type: c.type || 'public-key',
      id: b64urlToBuf(c.id),
      transports: c.transports,
    })),
  }
}

export function toRequestOptions(options: any): PublicKeyCredentialRequestOptions {
  const o = options
  return {
    challenge: b64urlToBuf(o.challenge),
    timeout: o.timeout,
    rpId: o.rpId,
    userVerification: o.userVerification,
    allowCredentials: (o.allowCredentials || []).map((c: any) => ({
      type: c.type || 'public-key',
      id: b64urlToBuf(c.id),
      transports: c.transports,
    })),
  }
}

export function credentialToJson(cred: PublicKeyCredential) {
  const att = cred.response as AuthenticatorAttestationResponse
  return {
    id: cred.id,
    rawId: bufToB64url(cred.rawId),
    type: cred.type,
    response: {
      clientDataJSON: bufToB64url(att.clientDataJSON),
      attestationObject: bufToB64url(att.attestationObject),
    },
  }
}

export function assertionToJson(cred: PublicKeyCredential) {
  const ass = cred.response as AuthenticatorAssertionResponse
  return {
    id: cred.id,
    rawId: bufToB64url(cred.rawId),
    type: cred.type,
    response: {
      clientDataJSON: bufToB64url(ass.clientDataJSON),
      authenticatorData: bufToB64url(ass.authenticatorData),
      signature: bufToB64url(ass.signature),
      userHandle: ass.userHandle ? bufToB64url(ass.userHandle) : null,
    },
  }
}

export function webAuthnSupported() {
  return typeof window !== 'undefined' && !!window.PublicKeyCredential
}
