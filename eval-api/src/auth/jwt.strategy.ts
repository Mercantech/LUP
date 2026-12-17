import { Injectable } from '@nestjs/common';
import { PassportStrategy } from '@nestjs/passport';
import { ExtractJwt, Strategy } from 'passport-jwt';
import { decodeProtectedHeader } from 'jose';
import { passportJwtSecret } from 'jwks-rsa';
import { AuthService } from './auth.service';
import { MercantecJwtPayload } from './mercantec-jwt';

@Injectable()
export class JwtStrategy extends PassportStrategy(Strategy) {
  constructor(private readonly authService: AuthService) {
    const issuer =
      process.env.AUTH_ISSUER?.trim() || 'https://auth.mercantec.tech';
    const audience =
      process.env.AUTH_AUDIENCE?.trim() || 'mercantec-apps';
    const jwksUri =
      process.env.JWKS_URI?.trim() ||
      `${issuer.replace(/\/$/, '')}/.well-known/jwks.json`;

    const bearer = ExtractJwt.fromAuthHeaderAsBearerToken();
    super({
      jwtFromRequest: (request) => {
        const token = bearer(request);
        if (!token) return null;
        try {
          // jwks-rsa can otherwise accept a missing kid on a single-key issuer.
          const { kid, alg } = decodeProtectedHeader(token);
          return alg === 'RS256' && typeof kid === 'string' && kid.trim() ? token : null;
        } catch {
          return null;
        }
      },
      ignoreExpiration: false,
      audience,
      issuer,
      algorithms: ['RS256'],
      secretOrKeyProvider: passportJwtSecret({
        cache: true,
        rateLimit: true,
        jwksRequestsPerMinute: 10,
        jwksUri,
      }),
    });
  }

  async validate(payload: MercantecJwtPayload) {
    return this.authService.ensureFromClaims(payload);
  }
}
