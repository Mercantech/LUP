export type MercantecJwtPayload = {
  sub: string;
  exp: number;
  role?: string | string[];
  roles?: string | string[];
  iss?: string;
  aud?: string | string[];
};
