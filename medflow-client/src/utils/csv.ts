/** Minimal CSV reading and the column rules for the patient import. */

/** Parses CSV text (RFC 4180 quoting, BOM, CRLF) with the delimiter guessed from the first line: comma, semicolon or tab. */
export function parseCsv(input: string): string[][] {
  const text = input.replace(/^\uFEFF/, '')
  const firstLine = text.split(/\r?\n/, 1)[0] ?? ''
  const delimiter = [';', '\t', ','].map(d => ({ d, n: firstLine.split(d).length })).sort((a, b) => b.n - a.n)[0].d

  const rows: string[][] = []
  let row: string[] = []
  let field = ''
  let quoted = false
  for (let i = 0; i < text.length; i++) {
    const c = text[i]
    if (quoted) {
      if (c === '"' && text[i + 1] === '"') { field += '"'; i++ }
      else if (c === '"') quoted = false
      else field += c
    } else if (c === '"') quoted = true
    else if (c === delimiter) { row.push(field); field = '' }
    else if (c === '\n' || c === '\r') {
      if (c === '\r' && text[i + 1] === '\n') i++
      row.push(field); field = ''
      rows.push(row); row = []
    } else field += c
  }
  if (field !== '' || row.length > 0) { row.push(field); rows.push(row) }
  // Drop rows that are entirely empty (trailing blank lines)
  return rows.filter(r => r.some(v => v.trim() !== ''))
}

export const IMPORT_FIELDS = [
  'firstName', 'lastName', 'dateOfBirth', 'gender', 'bloodType', 'email', 'phone', 'address', 'city', 'state', 'zipCode',
  'primaryCondition', 'allergies', 'notes', 'insuranceProvider', 'insurancePolicyNumber',
] as const
export type ImportField = typeof IMPORT_FIELDS[number]
export const REQUIRED_IMPORT_FIELDS: ImportField[] = ['firstName', 'lastName', 'dateOfBirth']

const fold = (s: string) => s.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase().replace(/[^a-z0-9]/g, '')

const ALIASES: Record<ImportField, string[]> = {
  firstName: ['nombre', 'nombres', 'firstname', 'givenname', 'name'],
  lastName: ['apellidos', 'apellido', 'lastname', 'surname', 'familyname'],
  dateOfBirth: ['fechadenacimiento', 'fechanacimiento', 'nacimiento', 'dateofbirth', 'dob', 'birthdate', 'birthday'],
  gender: ['sexo', 'genero', 'gender', 'sex'],
  bloodType: ['gruposanguineo', 'tiposanguineo', 'sangre', 'bloodtype', 'bloodgroup'],
  email: ['correo', 'correoelectronico', 'email', 'mail', 'emailaddress'],
  phone: ['telefono', 'movil', 'celular', 'phone', 'mobile', 'phonenumber'],
  address: ['direccion', 'domicilio', 'address', 'street'],
  city: ['ciudad', 'poblacion', 'localidad', 'city', 'town'],
  state: ['provincia', 'estado', 'state', 'region'],
  zipCode: ['codigopostal', 'cp', 'zip', 'zipcode', 'postalcode', 'postcode'],
  primaryCondition: ['condicionprincipal', 'diagnostico', 'condicion', 'primarycondition', 'condition', 'diagnosis'],
  allergies: ['alergias', 'allergies'],
  notes: ['notas', 'observaciones', 'comentarios', 'notes', 'comments'],
  insuranceProvider: ['aseguradora', 'seguro', 'mutua', 'insuranceprovider', 'insurance', 'insurer'],
  insurancePolicyNumber: ['numerodepoliza', 'poliza', 'numeropoliza', 'insurancepolicynumber', 'policynumber', 'policy'],
}

/** Suggests, for each field, the index of the header that looks like it (Spanish or English names). Undefined when none does. */
export function guessMapping(headers: string[]): Partial<Record<ImportField, number>> {
  const folded = headers.map(fold)
  const mapping: Partial<Record<ImportField, number>> = {}
  const used = new Set<number>()
  for (const field of IMPORT_FIELDS) {
    const idx = folded.findIndex((h, i) => !used.has(i) && ALIASES[field].includes(h))
    if (idx >= 0) { mapping[field] = idx; used.add(idx) }
  }
  return mapping
}

/** The downloadable Spanish template: header and one example row, with a BOM so Excel reads accents correctly. */
export const TEMPLATE_CSV =
  '\uFEFFNombre;Apellidos;Fecha de nacimiento;Sexo;Grupo sanguíneo;Correo electrónico;Teléfono;Dirección;Ciudad;Provincia;Código postal;Condición principal;Alergias;Notas;Aseguradora;Número de póliza\r\n' +
  'Lucía;Fernández Ruiz;10/03/1984;Mujer;A+;lucia@example.com;600123456;Calle Mayor 1;Madrid;Madrid;28001;Hipertensión;Penicilina;;Mutua Ejemplo;123456\r\n'
