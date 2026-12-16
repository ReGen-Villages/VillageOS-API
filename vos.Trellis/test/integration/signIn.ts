//   VOS_INTEGRATION_URL       default https://localhost:7243
//   VOS_INTEGRATION_USERNAME  default admin
//   VOS_INTEGRATION_PASSWORD  default admin
//   VOS_INTEGRATION_MODEL     the model to sign in to, when the platform serves several

export const BASE_URL = process.env.VOS_INTEGRATION_URL || 'https://localhost:7243';
const USERNAME = process.env.VOS_INTEGRATION_USERNAME || 'admin';
const PASSWORD = process.env.VOS_INTEGRATION_PASSWORD || 'admin';
const MODEL = process.env.VOS_INTEGRATION_MODEL;

interface ModelChoiceResponse {
  models?: { Id: string; Name: string }[];
}

async function requestToken(modelId?: string) {
  const body: Record<string, string> = { Username: USERNAME, Password: PASSWORD };
  if (modelId) body.ModelId = modelId;
  return fetch(`${BASE_URL}/api/auth/login`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  });
}

async function tokenOf(response: Response): Promise<string> {
  if (!response.ok) {
    throw new Error(`Could not sign in to ${BASE_URL}: ${response.status} ${await response.text()}`);
  }
  return ((await response.json()) as { token: string }).token;
}

async function modelsOffered(response: Response): Promise<{ Id: string; Name: string }[]> {
  return response.status === 400 ? ((await response.clone().json()) as ModelChoiceResponse).models ?? [] : [];
}

export async function login(): Promise<string> {
  let response = await requestToken(MODEL);
  if (!MODEL) {
    const offered = (await modelsOffered(response))[0]?.Id;
    if (offered) response = await requestToken(offered);
  }
  return tokenOf(response);
}

export async function signInToEveryModel(): Promise<{ modelName: string; token: string }[]> {
  const response = await requestToken();
  const offered = await modelsOffered(response);
  if (offered.length === 0) return [{ modelName: 'the one model served', token: await tokenOf(response) }];
  const signedIn: { modelName: string; token: string }[] = [];
  for (const model of offered) signedIn.push({ modelName: model.Name, token: await tokenOf(await requestToken(model.Id)) });
  return signedIn;
}
