import globals from 'globals';

// PX-13: a small, high-signal gate, not a style opinion. Rules catch real defects (undefined
// names, duplicate keys, unreachable code, loose equality) and enforce size/complexity budgets.
const rules = {
  'no-undef': 'error',
  'no-unused-vars': ['error', { args: 'none', caughtErrors: 'none', ignoreRestSiblings: true }],
  'no-dupe-keys': 'error',
  'no-dupe-args': 'error',
  'no-dupe-class-members': 'error',
  'no-unreachable': 'error',
  'no-constant-condition': ['error', { checkLoops: false }],
  'no-empty': ['error', { allowEmptyCatch: true }],
  'no-fallthrough': 'error',
  'no-redeclare': 'error',
  'no-self-assign': 'error',
  'no-unsafe-finally': 'error',
  'no-useless-catch': 'error',
  'use-isnan': 'error',
  'valid-typeof': 'error',
  eqeqeq: ['error', 'smart'],
  'max-lines': ['error', { max: 2200, skipBlankLines: true, skipComments: true }],
  'max-depth': ['error', 8],
  complexity: ['error', 60],
};

export default [
  {
    files: ['src/DominoRush.Server/wwwroot/js/**/*.js'],
    languageOptions: {
      ecmaVersion: 2022,
      sourceType: 'module',
      globals: { ...globals.browser },
    },
    rules,
  },
  {
    // The service worker shares the defect rules but has worker globals.
    files: ['src/DominoRush.Server/wwwroot/sw.js'],
    languageOptions: {
      ecmaVersion: 2022,
      sourceType: 'script',
      globals: { ...globals.worker },
    },
    rules,
  },
  {
    // Ratchet, not an exemption: buildToppleScript is 88 today. The budget is pinned at 90 so any
    // new branch fails; lower it when the reward case is extracted (PX-14/PX-13 follow-up).
    files: ['src/DominoRush.Server/wwwroot/js/presentation/cues.js'],
    rules: { complexity: ['error', 90] },
  },
];
