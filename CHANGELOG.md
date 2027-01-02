# Changelog

What each release changed for you, newest first. Each line is a commit's summary, linked to its full description and diff. Releases before 2.1.1 are described by their release commits.

## 4.11.0 - 2027-01-02

### Features

- Downloads: check each file against its SHA-256 before it replaces yours ([`c624eda`](https://github.com/internetdata/sdk-dotnet/commit/c624eda011498666613213fb6c12ea73744e8560))
- Lookups: read how the registry lists an abuse contact, as Abuse.Kind ([`928d339`](https://github.com/internetdata/sdk-dotnet/commit/928d339f70fbd89830cb026c7b8d7dee20cb7d64))
- Warn once when an API key is given but empty ([`683a9e0`](https://github.com/internetdata/sdk-dotnet/commit/683a9e09199fe2c96a5b1d31106bdc23d7d3fcc7))
- Warn of an empty API key once for one options object ([`1945abf`](https://github.com/internetdata/sdk-dotnet/commit/1945abfced973457540e82abba003f048c25919d))

### Fixes

- Middleware: skip empty any-of alternatives and refuse an empty condition list ([`7b83597`](https://github.com/internetdata/sdk-dotnet/commit/7b83597d570f4af230b95caab2e9d24b52eaf65c))
- Middleware: recognize more crawlers ([`eea123c`](https://github.com/internetdata/sdk-dotnet/commit/eea123ced0b9012b6a74c34e48193d393d91dcc9))

## 4.10.1 - 2026-12-30

### Fixes

- Take the published spec of 2026-12-29: new words for a low ISP proxy confidence ([`41c33c9`](https://github.com/internetdata/sdk-dotnet/commit/41c33c9bf8c279aa80d6a47c617f83363f2de56b))
- Refuse a BaseUrl with an @ anywhere past its host ([`5dd5e6b`](https://github.com/internetdata/sdk-dotnet/commit/5dd5e6b96726d07025288638ebd290abd2a93bec))
- Middleware: write its options as JSON once callbacks are set ([`b232df7`](https://github.com/internetdata/sdk-dotnet/commit/b232df70f3fc0d042562c9026e85b7ce9da983b3))
- Lookups: give each caller its own copy of a cached answer ([`e206f6b`](https://github.com/internetdata/sdk-dotnet/commit/e206f6bb6f8391e2cf922f21e43e74626c868c00))
- Middleware: recognize more crawlers ([`8bd3fd7`](https://github.com/internetdata/sdk-dotnet/commit/8bd3fd74b93e58a19fbcad5628eaed7f7a012f0a))
- Keep a BaseUrl's login out of the authorization URL however it is written ([`fdcc248`](https://github.com/internetdata/sdk-dotnet/commit/fdcc248324cd349263229b50ea3ead96d0980f41))

## 4.10.0 - 2026-12-29

### Fixes

- Middleware: read a visitor's address that a proxy wrote with its port ([`09e45c3`](https://github.com/internetdata/sdk-dotnet/commit/09e45c3f77d6e57e274a3bfd2bd7aba5d5ef9ee0))
- Refuse a BaseUrl whose password ends the host early ([`f11b299`](https://github.com/internetdata/sdk-dotnet/commit/f11b299c1eb90cdf909f269c348f4ffa7142aa3e))
- Refuse a BaseUrl whose password ends before a dotless host or behind \\ ([`e2f80b2`](https://github.com/internetdata/sdk-dotnet/commit/e2f80b26b475cfe638fdeeee2562f196af8d31dc))
- Leave the API key and a base URL's login out of options written as JSON ([`364fdd8`](https://github.com/internetdata/sdk-dotnet/commit/364fdd826c332eb6fa2746aa04013221b4119bbf))
- Leave a supplied HttpClient and half a password out of options written as JSON ([`9213500`](https://github.com/internetdata/sdk-dotnet/commit/9213500ec0f4bb5c131396fdc9eb75a64b5e7475))
- Middleware: recognize three more crawlers ([`200f9d4`](https://github.com/internetdata/sdk-dotnet/commit/200f9d47d58d957182141e24d8217cc2b0152715))

## 4.9.0 - 2026-12-28

### Features

- Lookups: say how a proxy matched, and mark CapReached obsolete ([`eb37507`](https://github.com/internetdata/sdk-dotnet/commit/eb37507c9bf9519758d3204023b7919f9ac9d0e4))

### Fixes

- Batches: cut requests by size too, so over-long lines fail alone ([`d96e222`](https://github.com/internetdata/sdk-dotnet/commit/d96e22228b418bbf348139872f0bae1e74195ce1))
- Batches: a missing or unreadable entry carries the status served ([`1b76f17`](https://github.com/internetdata/sdk-dotnet/commit/1b76f178a2b846fbcc79d9a15b1ef93b7c76c933))
- Downloads: hand back only a whole http or https link ([`c53751b`](https://github.com/internetdata/sdk-dotnet/commit/c53751b8f71cc9a025b5ea6e49e14cbe22b5e6c3))
- Middleware: recognize five more crawlers ([`61e03eb`](https://github.com/internetdata/sdk-dotnet/commit/61e03eb515c38ff380e3387d29eb9f5bf9baaa0d))

## 4.8.1 - 2026-12-27

### Fixes

- AllowBots: stop reading a very long User-Agent for a crawler's name ([`6fc927d`](https://github.com/internetdata/sdk-dotnet/commit/6fc927d89e1189f45bb03bc95d4256b6eb430350))
- Middleware: log nothing for a 404 to a zoned address ([`a4e577e`](https://github.com/internetdata/sdk-dotnet/commit/a4e577ef5f55c3f489fd6d65c9c1b456a443138a))
- Refuse a BaseUrl that holds a query or a fragment ([`39d89ad`](https://github.com/internetdata/sdk-dotnet/commit/39d89ad9a1789c59d628f9886ced0814fd52e07e))
- OAuth: ask the apex when the API's base URL holds a login ([`2d3776f`](https://github.com/internetdata/sdk-dotnet/commit/2d3776f4a32ea9a503dacd4b8d1fa6768f80daa5))
- Middleware: read four more crawlers' names ([`6460647`](https://github.com/internetdata/sdk-dotnet/commit/646064737d5a04d63a769b90d48907f74642a189))

## 4.8.0 - 2026-12-26

### Features

- Take API spec 2026.12.25: a place's region and how exact its point is ([`cbcbb19`](https://github.com/internetdata/sdk-dotnet/commit/cbcbb191dcc481d495b803782c200caf0d71397f))
- Middleware: log a wrong base URL, which answers every lookup with a 404 ([`66a3843`](https://github.com/internetdata/sdk-dotnet/commit/66a384323289c951819674a1a6a59ec0ec44f92d))

### Fixes

- LookupAsync: refuse text that is no IP address without repeating it ([`528df7d`](https://github.com/internetdata/sdk-dotnet/commit/528df7da68700fb2018c2b797cfffe0b58e810a5))
- Refuse a lookup, AS or domain answer holding a null where the API sends none ([`968dcd7`](https://github.com/internetdata/sdk-dotnet/commit/968dcd7945b57bf98c2069ce7f295fb6358aa434))
- Read a well-formed answer under any 2xx, not the documented 200 alone ([`5640cf2`](https://github.com/internetdata/sdk-dotnet/commit/5640cf21ceca4c234499497e9406a49c51a4170a))
- LookupDomainAsync: refuse ".", ".." and a blank domain with nothing sent ([`0dbbdcb`](https://github.com/internetdata/sdk-dotnet/commit/0dbbdcbe301563ecf72ced0d523855b069c6114e))
- IsBogon: an address with an empty zone is no address ([`71babc7`](https://github.com/internetdata/sdk-dotnet/commit/71babc7f6fbbc51eb2903d2165fa66d2681b109f))
- Refuse a BaseUrl no request can be built from when the client is built ([`153282f`](https://github.com/internetdata/sdk-dotnet/commit/153282f174cf33a47fa47fe5346d6c02176d4d74))
- AuthorizationUrl: leave out a user and password held in the base URL ([`83ddcb5`](https://github.com/internetdata/sdk-dotnet/commit/83ddcb52557a770ffecf04ddcc168cb20252d8d0))
- Downloads: report a link that cannot be fetched, or a cut transfer, as InternetDataException ([`b7a29cc`](https://github.com/internetdata/sdk-dotnet/commit/b7a29cc7dfc5f781ce8b17d123d9f10b81c68351))
- Middleware: recognize eight more crawlers ([`c226a7f`](https://github.com/internetdata/sdk-dotnet/commit/c226a7f36dcbcf630f246cc3705d78a6813f10c2))

## 4.7.0 - 2026-12-25

### Features

- Middleware: say when a crawler's agent was withheld from the lookup ([`95ea08e`](https://github.com/internetdata/sdk-dotnet/commit/95ea08ec5445d7ea8385dc022a3abc675e940dac))

### Fixes

- Report a value too long for a URL as a BadRequest, with nothing sent ([`72ff8a1`](https://github.com/internetdata/sdk-dotnet/commit/72ff8a113b2aa4e1aac185448ea4cfca137ea1a7))
- Middleware: recognize seven more crawlers ([`77803ae`](https://github.com/internetdata/sdk-dotnet/commit/77803ae19212a7ec8baea2abb65cb7a49e6166d0))

## 4.6.1 - 2026-12-24

### Fixes

- Report a connection reset mid-answer as a retried Network error ([`7b919fa`](https://github.com/internetdata/sdk-dotnet/commit/7b919fad6859085f51d2d39afbd64b63d2e0253a))

## 4.6.0 - 2026-12-24

### Features

- Middleware: log a refused API key, a failed lookup and a missing key ([`b811908`](https://github.com/internetdata/sdk-dotnet/commit/b811908ddc2bfcf4e7b33a3be5dc0453573954b5))

### Fixes

- Middleware: cut a long User-Agent, so it no longer throws or gets past a block ([`ba321a3`](https://github.com/internetdata/sdk-dotnet/commit/ba321a3f7339f9fa76955ea0d1851c26b189209e))
- Cache: refuse a TTL or size it cannot hold when the client is built ([`57262a6`](https://github.com/internetdata/sdk-dotnet/commit/57262a64dc58852b816cbcaaaae7ddf6312d59c6))
- Batch: an entry that cannot be read fails only its own address, and the chunk is not sent again ([`54e0b0a`](https://github.com/internetdata/sdk-dotnet/commit/54e0b0a90eff7100d6388de5146d3cd40604e030))
- Trimming: keep the whole library in an app published with PublishTrimmed ([`13425ae`](https://github.com/internetdata/sdk-dotnet/commit/13425ae7eabe046ddb632880c2929b3788eccfb2))
- Trimming: OAuth calls work in a trimmed app too ([`bce93a9`](https://github.com/internetdata/sdk-dotnet/commit/bce93a96b4e033f3040fcaecb206589afd8accfb))
- Answers: read every first_seen and last_seen as a calendar day ([`2666997`](https://github.com/internetdata/sdk-dotnet/commit/2666997dfd7914c196fcbff411308db80f9d6977))
- OAuth: read a refusal's Retry-After as the server sent it ([`449e17d`](https://github.com/internetdata/sdk-dotnet/commit/449e17ddf1bd00d8fbe9de51050b753bb1e31be3))
- Bogon: read only a dotted IPv4 address as one ([`d89bb7f`](https://github.com/internetdata/sdk-dotnet/commit/d89bb7f0aa835cff6b6d4d2fba68506b0c80d999))
- Middleware: AllowBots sends the User-Agent of 8 more named crawlers ([`3d55dab`](https://github.com/internetdata/sdk-dotnet/commit/3d55dab136799c10759c8577e5a2c49951a139f2))

## 4.5.2 - 2026-12-23

### Fixes

- Spec 2026.12.22.2: a spent quota, and is_tor as any Tor node ([`4ccd444`](https://github.com/internetdata/sdk-dotnet/commit/4ccd44438d8de7ced98927582ea5726fbf34b224))
- Middleware: AllowBots sends the User-Agent of 14 more named crawlers ([`1591b36`](https://github.com/internetdata/sdk-dotnet/commit/1591b363ae837dc571681b854c3ef21784f15226))
- Middleware: refuse a bound written as a plain map, and report a condition nested inside a number, a string or a flag ([`de1bd18`](https://github.com/internetdata/sdk-dotnet/commit/de1bd1820d8e5db6d4c876e77dac803e3c68e442))
- Middleware: AllowBots remembers only public addresses, each under one text ([`0443b2b`](https://github.com/internetdata/sdk-dotnet/commit/0443b2bb6448bb57e3a7f37389acd3e5ca1bd78a))
- Middleware: name a non-public client address without its zone ([`dad1fa4`](https://github.com/internetdata/sdk-dotnet/commit/dad1fa40735cf096ae0e2298ffd74f55e6e80eec))
- Middleware: warn of a non-public client address once, whatever the address ([`bcb2450`](https://github.com/internetdata/sdk-dotnet/commit/bcb2450b6195bff6f0b7f1a129dc8104734cfcdd))
- Cache: one entry for every spelling of an IPv6 address ([`e392483`](https://github.com/internetdata/sdk-dotnet/commit/e39248317f28e43a4dcc871914d2cf4863dfb2a7))
- Bogon: judge a zoned IPv6 address without its zone ([`8ec733f`](https://github.com/internetdata/sdk-dotnet/commit/8ec733f96646acd2e9e917185978812e53cb0313))
- Spec 2026.12.22: how sure a confidence is, reworded ([`4b4ef64`](https://github.com/internetdata/sdk-dotnet/commit/4b4ef64a993edce66d2d5ae708247576311485eb))
- Middleware: AllowBots sends the User-Agent of Klaviyo's crawler ([`a5aa2ca`](https://github.com/internetdata/sdk-dotnet/commit/a5aa2ca29c0ce285bd91ffc05bae8cccb6226847))
- Middleware: AllowBots sends the User-Agent of 6 more named crawlers ([`53627e5`](https://github.com/internetdata/sdk-dotnet/commit/53627e5e5f57183b51d97af361b1243a5e921db1))

## 4.5.1 - 2026-12-20

### Fixes

- Middleware: a bound with a NaN limit is refused when it is built ([`347c8de`](https://github.com/internetdata/sdk-dotnet/commit/347c8de7be9f6e35363f5cb1821c860deb3792cc))
- A redirect to a database file without a link is a retried server error ([`2217c6a`](https://github.com/internetdata/sdk-dotnet/commit/2217c6ac5f4894e0516a353ff766b4f5999e1bf9))
- Middleware: AllowBots sends the User-Agent of 6 more named crawlers ([`3ab4ee8`](https://github.com/internetdata/sdk-dotnet/commit/3ab4ee8d93e4fbdbe4ed01e45d6355faa21573c3))
- Middleware: AllowBots sends the User-Agent of 7 more named crawlers ([`c7b8528`](https://github.com/internetdata/sdk-dotnet/commit/c7b8528f4999740b89013185f13680c8803133a2))
- Middleware: AllowBots sends the User-Agent of 2 more named crawlers ([`fe65049`](https://github.com/internetdata/sdk-dotnet/commit/fe65049150b24cfb8f6ccafdb5c449bf4708f4a5))
- Middleware: AllowBots sends the User-Agent of 4 more named crawlers ([`6a06d7d`](https://github.com/internetdata/sdk-dotnet/commit/6a06d7da45a425ceafd745ad8fd79622166f7016))
- Re-pin the spec to 2026.12.19: other_origins items are int64 ([`5cb5fd7`](https://github.com/internetdata/sdk-dotnet/commit/5cb5fd7ab20f65aac69dd57a1fa0686dbf2c43a2))

## 4.5.0 - 2026-12-16

### Features

- Read whether an address is in IP Place: IsPlace and Place ([`7b72bdc`](https://github.com/internetdata/sdk-dotnet/commit/7b72bdcf4c24cad83d5fbeb53506efef5f048bc8))

### Fixes

- Word a capped answer as the organization's quota being used up ([`304c792`](https://github.com/internetdata/sdk-dotnet/commit/304c7926013672daa4e13cf8612f4fcd8607d196))
- Middleware: AllowBots sends the User-Agent of 2 more named crawlers ([`5060afe`](https://github.com/internetdata/sdk-dotnet/commit/5060afee746c82700ce01df7d061912a26439a9e))
- Middleware: AllowBots sends the User-Agent of 5 more named crawlers ([`0f6b155`](https://github.com/internetdata/sdk-dotnet/commit/0f6b1550cd3fcc25681d34e264117e4efc3c9628))
- Middleware: AllowBots sends the User-Agent of 4 more named crawlers ([`52d4207`](https://github.com/internetdata/sdk-dotnet/commit/52d42078e40f10aa16a0f4df9e189cff44df196a))
- Middleware: AllowBots sends the User-Agent of 7 more named crawlers ([`9d787da`](https://github.com/internetdata/sdk-dotnet/commit/9d787da5bc9f96b4b1f12bedf131a8917d74708c))
- Spec 2026.12.14.2: what a paid plan answers, with no plan named ([`49dd0e7`](https://github.com/internetdata/sdk-dotnet/commit/49dd0e7cbe4f2f18e1bf9be369b6dbb3ce4332c6))
- Spec 2026.12.14: an ISP proxy's medium confidence, reworded ([`0f515dc`](https://github.com/internetdata/sdk-dotnet/commit/0f515dcae4fd9c0bf0d2cb3569a0a97524335469))
- Spec 2026.12.12.2: two response examples follow what the API answers ([`7737a39`](https://github.com/internetdata/sdk-dotnet/commit/7737a3985ab0c5e21005af75039897c33ce3847c))

## 4.4.0 - 2026-12-11

### Features

- Read the domains an organization's IP ranges are listed under: ip_ranges.domains and a range's domain ([`e45fcb8`](https://github.com/internetdata/sdk-dotnet/commit/e45fcb8d926edec0717582add762f86781e3924f))
- Middleware: AllowBots sends the User-Agent of 9 more named crawlers ([`94a4129`](https://github.com/internetdata/sdk-dotnet/commit/94a4129ca8ba8ba08520e10590dd9e8e38b37ca9))
- Five more crawler terms, and five more OAuth host test vectors ([`b802cd8`](https://github.com/internetdata/sdk-dotnet/commit/b802cd861906b0883b17b5bf4bc42c085461131e))
- Middleware: AllowBots sends the User-Agent of 5 more named crawlers ([`7e7796f`](https://github.com/internetdata/sdk-dotnet/commit/7e7796f0b82930168b526b4fb72bef528f0f846f))

## 4.3.1 - 2026-12-08

### Fixes

- Middleware: AllowBots sends the User-Agent of 36 more named crawlers ([`a62493d`](https://github.com/internetdata/sdk-dotnet/commit/a62493d3f5ac678d54713c4836c8af5d173226b1))

## 4.3.0 - 2026-12-07

### Fixes

- Middleware: log a spent quota (429 quota_exceeded) once a minute ([`62cec25`](https://github.com/internetdata/sdk-dotnet/commit/62cec25962a9d5b5ed6fe0ff9c436f0aaf8f1cff))
- Spec 2026.12.06: is_pubproxy names its 90-day window; list and downloads document a 503 ([`26ebe7f`](https://github.com/internetdata/sdk-dotnet/commit/26ebe7f201a7fcf584eb4297db83156ebf8c218c))

## 4.2.0 - 2026-12-05

### Features

- Read whether an address is an ISP proxy: IsIspproxy and Ispproxy ([`9865c6d`](https://github.com/internetdata/sdk-dotnet/commit/9865c6d0e2f03d67fcfb0b16cae5117a8366dd0c))

### Fixes

- Docs: a free key answers the basics on its quota, and examples pass a key ([`3c606a7`](https://github.com/internetdata/sdk-dotnet/commit/3c606a7919307b2a3fd0e4615301b477c759b5c2))

## 4.1.0 - 2026-12-03

### Features

- Add reverse_ip, reverse_asn, reverse_ns, reverse_mx and a domain's company; deprecate hosted_domains and cohosted_domains ([`eb3904d`](https://github.com/internetdata/sdk-dotnet/commit/eb3904d7b6e8e81b25258896931823741b8d8c8c))

## 4.0.1 - 2026-11-30

### Fixes

- Read a database refusal's error before its rc, as every other answer does ([`455296b`](https://github.com/internetdata/sdk-dotnet/commit/455296bc0995fbda53fff4ba14ab55d7ebc97bc3))
- Spec 2026.11.29: the account endpoints take an OAuth token, members typed ([`ab2979a`](https://github.com/internetdata/sdk-dotnet/commit/ab2979ae98ba3165b390d58216ed960cf73b42b0))

## 4.0.0 - 2026-11-29

### Breaking changes

- Raise a capped answer as quota_exceeded, with the answer as its result ([`71ea547`](https://github.com/internetdata/sdk-dotnet/commit/71ea5474504465acfa1f79f05cdbb3a5aa2a2b62))
- Read a missing flag, AS type, company or abuse contact as null, and drop trialExpired ([`2770a6b`](https://github.com/internetdata/sdk-dotnet/commit/2770a6bf5177c2465413419f64a921daafbc1f21))

### Features

- Middleware: a capped lookup fails open with nothing attached, and OnError hears quota_exceeded at most once a minute ([`71ea547`](https://github.com/internetdata/sdk-dotnet/commit/71ea5474504465acfa1f79f05cdbb3a5aa2a2b62))

## 3.5.0 - 2026-11-29

### Fixes

- Read an answer without the company or the abuse contact ([`896b87b`](https://github.com/internetdata/sdk-dotnet/commit/896b87b0b065c45bf0bf2316dca39a906459c58e))
- README: what a lookup without a key answers ([`ced8e21`](https://github.com/internetdata/sdk-dotnet/commit/ced8e2148ee79e90f577390fbbed8629561963fe))

## 3.4.0 - 2026-11-28

### Features

- Middleware: AllowBots sends only a crawler's User-Agent, at most four an address ([`b9dadf6`](https://github.com/internetdata/sdk-dotnet/commit/b9dadf699c1b271a67525bf6007416d79d0b117e))

### Fixes

- Middleware: a condition on the verdict is no plan gap for a request that sent no agent ([`e9413ea`](https://github.com/internetdata/sdk-dotnet/commit/e9413ea84448c1e270520410fbe7de2a21a03c57))
- Middleware: a bogon's answer reports no missing member ([`bd5dc4c`](https://github.com/internetdata/sdk-dotnet/commit/bd5dc4c44cdfc59082f3f02ceeae607cb4f5299d))
- Spec 2026.11.27: the free plan's trial is a window, no plan figure in a comment ([`32246b3`](https://github.com/internetdata/sdk-dotnet/commit/32246b3741e6548e96637b1a6edce456ead7e5e6))

## 3.3.0 - 2026-11-27

### Fixes

- Read an answer without the AS's type ([`3331856`](https://github.com/internetdata/sdk-dotnet/commit/3331856d74ee26b1aa2147fee7114cb3dc3f52ed))

## 3.2.0 - 2026-11-26

### Fixes

- Read a keyless answer without the bot, carrier, satellite and service flags ([`690708a`](https://github.com/internetdata/sdk-dotnet/commit/690708a55540432bcb0b9ad89d6358eb90fc94ec))

## 3.1.0 - 2026-11-25

### Features

- Send a visitor's user agent with a lookup or a batch ([`cba2c18`](https://github.com/internetdata/sdk-dotnet/commit/cba2c18d6f5feef2f0142c79e079ad54cc34a3f0))
- Middleware: AllowBots lets a verified crawler through ([`e42f7b0`](https://github.com/internetdata/sdk-dotnet/commit/e42f7b04bd170804862f3f0bdbf1109d332af3a2))

### Fixes

- Re-pin the spec to 2026.11.25, the user agent's verdict generated ([`6fc31fc`](https://github.com/internetdata/sdk-dotnet/commit/6fc31fc7457ffead0134355ec601b7a30889e691))

## 3.0.0 - 2026-11-24

### Breaking changes

- Read a tier, standing, license type, format or outcome the API adds ([`6442609`](https://github.com/internetdata/sdk-dotnet/commit/6442609d1074fa639e4b7da10ca64900fad4dce5))

### Features

- Match a middleware term on a list member when any element matches ([`374003f`](https://github.com/internetdata/sdk-dotnet/commit/374003f538da932f593fb6d43e51b967e730696b))

### Fixes

- Re-pin the spec to 2026.11.23: seen days stay strings ([`05ce357`](https://github.com/internetdata/sdk-dotnet/commit/05ce3578586cc5a7a3cce7a18800185472f20628))

## 2.15.2 - 2026-11-23

### Fixes

- Say what a bot's provider and provider name hold for an address that is not verified ([`d00f668`](https://github.com/internetdata/sdk-dotnet/commit/d00f6687f69329d490f9bed41dff14b239904918))

## 2.15.1 - 2026-11-23

### Fixes

- Refuse an answer missing the AS's country or RPKI status, as the API always sends them ([`db357df`](https://github.com/internetdata/sdk-dotnet/commit/db357dfd3fb96dd5dc2ebfbd8836184abccdebde))
- Send a batch's addresses alone, without null members beside them ([`8131b23`](https://github.com/internetdata/sdk-dotnet/commit/8131b2324fddec854556653072361ac8462b9e7c))

## 2.15.0 - 2026-11-22

### Features

- Read whether a bot uses an address, and whose: IsBot and Bot ([`6cd0b15`](https://github.com/internetdata/sdk-dotnet/commit/6cd0b15cc7aa51cca09df5bdf03445529947c339))

## 2.14.0 - 2026-11-20

### Features

- Read a paid domain answer's hosting, co-hosted domains, home page, redirects and backlinks ([`ac49bea`](https://github.com/internetdata/sdk-dotnet/commit/ac49beaaefd68fc13f2ba804c5d61f0a88fe30ed))

## 2.13.0 - 2026-11-20

### Features

- Name the SDK in every request's User-Agent ([`1677038`](https://github.com/internetdata/sdk-dotnet/commit/1677038433ebe03d1d071d8e2745ea34f9cb4417))

### Fixes

- Cache a spent trial's or a reached cap's answer for a minute at most ([`21d52f5`](https://github.com/internetdata/sdk-dotnet/commit/21d52f5cd15523a1d0333025ac2df09a7b668008))
- Re-pin the spec to 2026.11.20: reworded descriptions ([`4a60ad5`](https://github.com/internetdata/sdk-dotnet/commit/4a60ad50e0999ecc219f451ba8649dcb6c529e53))

## 2.12.1 - 2026-11-18

### Fixes

- Re-pin the spec to 2026.11.17 as republished: KEY_OVER_HTTP on the account 403 ([`8dc7fad`](https://github.com/internetdata/sdk-dotnet/commit/8dc7fadf67b5aedaa0ad8058d162c7201d9fe094))

## 2.12.0 - 2026-11-17

### Features

- Read cap_reached on a paid answer past its overage cap ([`5e87035`](https://github.com/internetdata/sdk-dotnet/commit/5e87035b370d91fe585a6eb9785f3027c2ccac38))

## 2.11.0 - 2026-11-16

### Features

- Read an AS's rank, neighbors and hosted domains, and the plan's name ([`2fc8417`](https://github.com/internetdata/sdk-dotnet/commit/2fc84170a4182e1db8b702a86b970f8437ca4ce9))

## 2.10.0 - 2026-11-15

### Features

- Read hosted_domains' 10 most popular domains ([`b33b1f9`](https://github.com/internetdata/sdk-dotnet/commit/b33b1f9a3315781c9ed5afc1e89ce92da88ea1e7))

## 2.9.1 - 2026-11-14

### Fixes

- Re-pin the spec to 2026.11.13 as republished: the ip.lookup scope 403 ([`784ceb2`](https://github.com/internetdata/sdk-dotnet/commit/784ceb2f00d9324beaf8efa4ce473d5e7af60524))

## 2.9.0 - 2026-11-14

### Features

- Add the framework middleware core ([`0b525d5`](https://github.com/internetdata/sdk-dotnet/commit/0b525d5b203b56b5e540a073cc8e4908db4679b4))

### Fixes

- Word the address refusal as every InternetData SDK does ([`e8021d9`](https://github.com/internetdata/sdk-dotnet/commit/e8021d9d89bc3c80c5604799285f2aa424ebc7ff))

## 2.8.0 - 2026-11-13

### Features

- Re-pin the spec to 2026.11.13: the lookups and the entitlement ([`218ab29`](https://github.com/internetdata/sdk-dotnet/commit/218ab29e5269ccd94a57d6f33fd5cd8176161d2f))
- Look up an address, an AS and a domain, on api.internetdata.io by default ([`a31d622`](https://github.com/internetdata/sdk-dotnet/commit/a31d622e18ae7d8a01b50e7b4ade345d54a4380f))
- Re-pin the spec to 2026.11.13 again: a detail object requires no member ([`d7bd454`](https://github.com/internetdata/sdk-dotnet/commit/d7bd454991c4d1abf513fc1adb186c2eaf3bee7f))
- Refuse a lookup of anything but an IP address before sending it ([`eae656d`](https://github.com/internetdata/sdk-dotnet/commit/eae656d56157c144feb115e449304f7f89daf646))

## 2.7.2 - 2026-11-11

### Fixes

- Refuse an OAuth answer whose list holds a null ([`1e9dfea`](https://github.com/internetdata/sdk-dotnet/commit/1e9dfea2342676e1f7e3eb2b4ff49d4d98114c53))
- Read Retry-After as the server sent it, not as .NET reformats it ([`9d271a6`](https://github.com/internetdata/sdk-dotnet/commit/9d271a6091f27064e036f62a974ce9cf4cfbbf8d))

## 2.7.1 - 2026-11-09

### Fixes

- Re-pin the spec to 2026.11.08: the token and revoke descriptions ([`08bf4ff`](https://github.com/internetdata/sdk-dotnet/commit/08bf4ff9b00a9db5616246e727832dfe2d293848))

## 2.7.0 - 2026-11-07

### Features

- Download a named build: DownloadUrlAsync, DownloadAsync and DownloadBytesAsync take a build ([`298cf19`](https://github.com/internetdata/sdk-dotnet/commit/298cf19287d9023c9f94d4ab6d3bbc39312a53ce))

## 2.6.5 - 2026-11-07

### Fixes

- End the device poll at its deadline without asking again ([`7736502`](https://github.com/internetdata/sdk-dotnet/commit/7736502a47fa5e3a4bbdf08a1e60d50ee2b14a8e))

## 2.6.4 - 2026-11-06

### Fixes

- Re-pin the spec to 2026.11.05: the download's build parameter ([`a1cf324`](https://github.com/internetdata/sdk-dotnet/commit/a1cf324f778d3ebff7b1a5e8311d770ef0241475))

## 2.6.3 - 2026-11-03

### Fixes

- Re-pin the spec to 2026.11.02: ID and IDs in its descriptions ([`d95d976`](https://github.com/internetdata/sdk-dotnet/commit/d95d976e923cbf10b0a0c00369d66260fe04f1cd))
- Write ID and IDs in prose, never id or ids ([`77994dd`](https://github.com/internetdata/sdk-dotnet/commit/77994dd4de5d7f641ef999bfc4dc9ed2af2cd647))

## 2.6.2 - 2026-10-29

### Fixes

- Read dates as RFC 3339, enums by name, and require a checksum's ID ([`56e70bb`](https://github.com/internetdata/sdk-dotnet/commit/56e70bbef5c65dd801806675781347b91ee87617))

## 2.6.1 - 2026-10-21

### Fixes

- Re-pin the spec to 2026.10.21: a 403 for a refused address ([`3c8a9f5`](https://github.com/internetdata/sdk-dotnet/commit/3c8a9f577b0f44772d8389661abaae7121a1a3a6))

## 2.6.0 - 2026-10-18

### Features

- Add Oauth.RegisterAsync, dynamic client registration ([`4cde9b0`](https://github.com/internetdata/sdk-dotnet/commit/4cde9b00dc11ced0d59a60bf4e933693ae0e2754))

### Fixes

- Re-pin the spec to 2026.10.18: client_id_issued_at is int64 ([`4547996`](https://github.com/internetdata/sdk-dotnet/commit/454799645b283639dbfaa4215976864d83774d68))

## 2.5.0 - 2026-10-17

### Features

- Re-pin the spec to 2026.10.16: dynamic client registration ([`ea5305e`](https://github.com/internetdata/sdk-dotnet/commit/ea5305e76c635a3ad3dcfcb18af083b0d53b45d7))

## 2.4.8 - 2026-10-16

### Fixes

- Refuse an API key holding a character outside ASCII where it is set ([`db83014`](https://github.com/internetdata/sdk-dotnet/commit/db83014b4572e56ef69f3cbf31a6936ebb8854b2))

## 2.4.7 - 2026-10-16

### Fixes

- Re-pin the spec to 2026.10.15: three descriptions in US spelling ([`b3056a5`](https://github.com/internetdata/sdk-dotnet/commit/b3056a50667222d580d95421b1b486d61292c8b5))

## 2.4.6 - 2026-10-14

### Fixes

- Retry an entry missing a member, the link's 200 and an OAuth 2xx ([`201c446`](https://github.com/internetdata/sdk-dotnet/commit/201c446ba6598db5c9dcfb08716b66c9a1ca2d2e))

## 2.4.5 - 2026-10-13

### Fixes

- Re-pin the spec to 2026.10.13: Open databases come with a license ([`ec13e72`](https://github.com/internetdata/sdk-dotnet/commit/ec13e7268b637612bdfeea3c2bcd21562e621480))

## 2.4.4 - 2026-10-12

### Fixes

- Fail an empty object from list, downloads or checksums ([`33fee55`](https://github.com/internetdata/sdk-dotnet/commit/33fee5579c235c52fc25f268045a33704bd63f11))

## 2.4.3 - 2026-10-11

### Fixes

- Retry a 200 the call cannot read, carrying its status ([`da22cf9`](https://github.com/internetdata/sdk-dotnet/commit/da22cf936b8eff477b5305816571052db7db6a76))

## 2.4.2 - 2026-10-11

### Fixes

- Read Retry-After as digits or an RFC 9110 date in GMT ([`2cca22c`](https://github.com/internetdata/sdk-dotnet/commit/2cca22c00000688a14018301a144b0006c17cfb2))
- Trim the API key, and refuse one holding a control character ([`857e676`](https://github.com/internetdata/sdk-dotnet/commit/857e6767d2217bc9e37c151b65f92ebf0b45e123))

## 2.4.1 - 2026-10-10

### Fixes

- Re-pin the spec to 2026.10.09: rotating a key needs apikeys.reveal ([`1f92821`](https://github.com/internetdata/sdk-dotnet/commit/1f9282149525338ad88911648cd30d172d1edf17))

## 2.4.0 - 2026-10-09

### Features

- Re-pin the spec to 2026.10.08, adding the Open databases' open flag ([`ee3bb8b`](https://github.com/internetdata/sdk-dotnet/commit/ee3bb8b97efd9a022bd33392dd05ece456f4acec))

## 2.3.2 - 2026-10-04

### Fixes

- End the poll's sleep at its deadline, in parts past Task.Delay's ceiling ([`d5b6b8c`](https://github.com/internetdata/sdk-dotnet/commit/d5b6b8cec5903f352b7988dcc79ef6c6c3145f28))
- Re-pin the spec to 2026.10.03: metadata needs no license ([`d9e8029`](https://github.com/internetdata/sdk-dotnet/commit/d9e8029531e40a571f7b5c76d77d99189cc5e4bf))

## 2.3.1 - 2026-10-01

### Fixes

- Reserve DownloadBytesAsync's array as the bytes arrive ([`785dd3a`](https://github.com/internetdata/sdk-dotnet/commit/785dd3a7011e25ece3bde43ce1a437129997752c))

## 2.3.0 - 2026-09-30

### Features

- Add the authorization code sign-in, with PKCE ([`5a61dde`](https://github.com/internetdata/sdk-dotnet/commit/5a61dde9a06ff5d00e0b04df74d51165a3bebb60))

## 2.2.0 - 2026-09-27

### Features

- Re-pin the spec to 2026.09.26, adding its evaluation-sample fields ([`3d3cc4b`](https://github.com/internetdata/sdk-dotnet/commit/3d3cc4be7b1d1ae48527d2d62f74270974c49222))

## 2.1.1 - 2026-09-22

### Fixes

- Wait out a Retry-After too long to count, and drop every trailing slash ([`58a4f08`](https://github.com/internetdata/sdk-dotnet/commit/58a4f08de7b436704c17a6f7774f3f59e016f05a))
