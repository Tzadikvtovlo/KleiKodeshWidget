# Third-Party Notices

This project incorporates and dynamically links the following third-party libraries:

1. **Kosher.Zmanim** (LGPL-2.1-only)
   - Used for Hebrew calendar dates, Daf Yomi, Parasha, Omer, and Halachic Zmanim calculations.
   - Dynamically linked as a separate assembly (`Kosher.Zmanim.dll`) in accordance with the GNU Lesser General Public License v2.1.

2. **Microsoft.WindowsAppSDK** & **Microsoft.Data.Sqlite** (MIT)
   - Used for Windows 11 Widgets Board & Feed integration and read-only SQLite access to local Seforim / annotations databases.

3. **KleiKodesh / KitveiHakodesh & Otzaria**
   - Deep-link protocol (`kitveihakodeshapp://`), icon artwork, city coordinates (`otzaria-cities.json`), and Zmanim parity definitions adapted from the open-source KleiKodesh & Otzaria ecosystems.
