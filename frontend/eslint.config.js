import antfu from '@antfu/eslint-config'

export default antfu({
  vue: true,
  typescript: true,
  formatters: {
    css: true,
    html: true,
    json: true,
    markdown: true,
  },
  rules: {
    'vue/max-attributes-per-line': ['warn', { singleline: 5, multiline: 2 }],
    'vue/component-name-in-template-casing': ['warn', 'PascalCase'],
    'node/prefer-global/process': 'off',
    'ts/no-redeclare': 'off',
  },
})
